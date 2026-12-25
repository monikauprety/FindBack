using System.Security.Cryptography;
using System.Text.RegularExpressions;
using FindBack.Application.Common;
using FindBack.Application.Security;
using FindBack.Application.Services;
using FindBack.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Auth;

/// <summary>
/// Sign-in through Firebase Authentication, FindBack sessions with rotating refresh tokens, profile management and
/// account deletion (FR-01, FR-02, FR-03).
/// <para>
/// Firebase owns the credentials: passwords, Google, Facebook and phone sign-in, email verification and password
/// reset all happen in the Firebase SDK on the client. The client then sends its Firebase ID token here. FindBack
/// keeps its own accounts (roles, account state, consent) linked to the Firebase user ID through Identity's
/// external-login table, and issues its own short-lived access token and refresh token as before.
/// </para>
/// </summary>
public sealed class AuthService(
    UserManager<ApplicationUser> users,
    IAppDbContext db,
    IAccessTokenFactory accessTokens,
    IFirebaseTokenVerifier firebase,
    SecretHasher hasher,
    AccountDeletionService deletion,
    AuditService audit,
    IOptions<JwtOptions> jwtOptions,
    IOptions<SecurityOptions> securityOptions,
    IOptions<FirebaseOptions> firebaseOptions,
    TimeProvider clock,
    ILogger<AuthService> logger)
{
    /// <summary>Login-provider name under which Firebase user IDs are stored in AspNetUserLogins.</summary>
    public const string FirebaseProvider = "Firebase";

    private static readonly Regex Phone = new(PhoneRules.Pattern, RegexOptions.Compiled);

    public async Task<AuthResult> FirebaseSignInAsync(FirebaseSignInRequest req, CancellationToken ct)
    {
        var identity = await firebase.VerifyAsync(req.IdToken, ct);
        var user = await users.FindByLoginAsync(FirebaseProvider, identity.Uid);

        if (user is null)
        {
            // A FindBack account always has a confirmed email address: deletion notices go there, and it is what an accepted claim shares.
            if (string.IsNullOrWhiteSpace(identity.Email))
                throw new AppException(403, "email_required", "Add your email address and confirm it, then continue.");
            if (!identity.EmailVerified)
                throw new AppException(403, "email_not_verified", "Please confirm your email address. Open the link we sent you, then continue.");

            user = await users.FindByEmailAsync(identity.Email.Trim());
            if (user is null || user.AccountState == AccountState.Deleted)
                user = await CreateAccountAsync(identity, req, ct);
            else
                await LinkAsync(user, identity, ct);
        }

        switch (user.AccountState)
        {
            case AccountState.Deactivated:
                throw AppException.Forbidden("This account has been deactivated by an administrator. Contact support if you believe this is a mistake.");
            case AccountState.Deleted:
                throw AppException.Unauthorized("invalid_firebase_token", "This account no longer exists.");
            case AccountState.PendingVerification:
                // An account from before Firebase sign-in that never confirmed its email.
                if (!identity.EmailVerified)
                    throw new AppException(403, "email_not_verified", "Please confirm your email address. Open the link we sent you, then continue.");
                await ConfirmEmailAsync(user);
                break;
        }

        return await IssueAsync(user, ct);
    }

    /// <summary>The first sign-in of a Firebase identity that has no FindBack account yet.</summary>
    private async Task<ApplicationUser> CreateAccountAsync(FirebaseIdentity identity, FirebaseSignInRequest req, CancellationToken ct)
    {
        var fullName = (req.FullName ?? string.Empty).Trim();
        var phone = (req.PhoneNumber ?? identity.PhoneNumber ?? string.Empty).Trim();
        if (fullName.Length == 0 && !req.AcceptPrivacyNotice)
            throw AppException.Conflict("registration_required", "Finish creating your FindBack account: add your name and phone number and accept the privacy notice.");

        var errors = new Dictionary<string, string[]>();
        if (fullName.Length is < 2 or > 100) errors[nameof(req.FullName)] = ["Enter your name (2 to 100 characters)."];
        if (!Phone.IsMatch(phone)) errors[nameof(req.PhoneNumber)] = [PhoneRules.Message];
        if (!req.AcceptPrivacyNotice) errors[nameof(req.AcceptPrivacyNotice)] = ["You must read and accept the privacy notice to create an account."];
        else if (!string.Equals(req.ConsentVersion, securityOptions.Value.CurrentConsentVersion, StringComparison.Ordinal))
            errors[nameof(req.ConsentVersion)] = ["The privacy notice has been updated. Please review the current version."];
        if (errors.Count > 0) throw new AppException(400, "validation_failed", "One or more fields are invalid.", errors);

        var now = clock.GetUtcNow().UtcDateTime;
        var email = identity.Email!.Trim();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            PhoneNumber = phone,
            PhoneNumberConfirmed = SameNumber(phone, identity.PhoneNumber),
            AccountState = AccountState.Active,
            CreatedAt = now,
            ConsentVersion = req.ConsentVersion!,
            ConsentAcceptedAt = now
        };

        // No local password: Firebase holds the credential.
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                throw AppException.Conflict("try_again", "Your account was being set up at the same moment. Please try again.");
            throw IdentityFailure(created, "profile");
        }

        await users.AddToRoleAsync(user, Roles.User);
        await AddFirebaseLoginAsync(user, identity);
        audit.Record(user.Id, "account.registered", "User", user.Id.ToString(), $"firebase:{identity.SignInProvider}");
        await db.SaveChangesAsync(ct);
        return user;
    }

    /// <summary>
    /// Links a Firebase identity to an existing account with the same, Firebase-verified, email address: the seeded
    /// administrator, an account from before Firebase sign-in, or the same person signing in another way.
    /// </summary>
    private async Task LinkAsync(ApplicationUser user, FirebaseIdentity identity, CancellationToken ct)
    {
        await AddFirebaseLoginAsync(user, identity);
        if (!user.EmailConfirmed) await ConfirmEmailAsync(user);
        audit.Record(user.Id, "account.firebase_linked", "User", user.Id.ToString(), identity.SignInProvider);
        await db.SaveChangesAsync(ct);
    }

    private async Task AddFirebaseLoginAsync(ApplicationUser user, FirebaseIdentity identity)
    {
        var result = await users.AddLoginAsync(user, new UserLoginInfo(FirebaseProvider, identity.Uid, "Firebase"));
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "LoginAlreadyAssociated"))
                throw AppException.Conflict("try_again", "Your account was being set up at the same moment. Please try again.");
            throw IdentityFailure(result, "login");
        }
    }

    private async Task ConfirmEmailAsync(ApplicationUser user)
    {
        user.EmailConfirmed = true;
        if (user.AccountState == AccountState.PendingVerification) user.AccountState = AccountState.Active;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) throw IdentityFailure(result, "profile");
    }

    public async Task<AuthResult> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = hasher.Hash("refresh", refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null) throw AppException.Unauthorized("invalid_refresh_token", "Your session has ended. Please sign in again.");

        if (stored.ExpiresAt < now) throw AppException.Unauthorized("invalid_refresh_token", "Your session has ended. Please sign in again.");

        if (stored.RevokedAt is null)
        {
            // Rotate atomically: of two requests racing with the same token, exactly one wins the update.
            var won = await db.RefreshTokens
                .Where(t => t.Id == stored.Id && t.RevokedAt == null)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.RevokedAt, now), ct) == 1;
            if (won) stored.RevokedAt = now;
        }
        else if (!InGraceWindow(stored, now) ||
                 // The session it was rotated into must still be alive: after sign-out everywhere, a recently rotated
                 // token must not bring the session back.
                 !await db.RefreshTokens.AnyAsync(t => t.Id == stored.ReplacedById && t.RevokedAt == null, ct))
        {
            // Reuse of a rotated token long after rotation suggests theft: revoke every session of the user.
            await RevokeAllAsync(stored.UserId, now, ct);
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Refresh token reuse detected; all sessions revoked for a user.");
            throw AppException.Unauthorized("invalid_refresh_token", "Your session has ended. Please sign in again.");
        }

        var user = await users.FindByIdAsync(stored.UserId.ToString());
        if (user is null || user.AccountState != AccountState.Active)
            throw AppException.Unauthorized("invalid_refresh_token", "Your session has ended. Please sign in again.");

        // Either this request rotated the token, or it lost a race moments ago (two tabs, a retried request):
        // both get a fresh session instead of being treated as an attacker.
        return await IssueAsync(user, ct, stored);
    }

    private bool InGraceWindow(RefreshToken token, DateTime now) =>
        token.RevokedAt is { } revoked && token.ReplacedById is not null &&
        now - revoked <= TimeSpan.FromSeconds(Math.Max(0, securityOptions.Value.RefreshReuseGraceSeconds));

    public async Task LogoutAsync(Guid userId, LogoutRequest req, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (req.AllDevices)
        {
            await RevokeAllAsync(userId, now, ct);
            var user = await users.FindByIdAsync(userId.ToString());
            if (user is not null) await users.UpdateSecurityStampAsync(user); // invalidates outstanding access tokens
        }
        else if (!string.IsNullOrWhiteSpace(req.RefreshToken))
        {
            var hash = hasher.Hash("refresh", req.RefreshToken);
            var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, ct);
            if (stored is not null && stored.RevokedAt is null) stored.RevokedAt = now;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<UserProfileDto> GetProfileAsync(Guid userId) => await ProfileAsync(await RequireUserAsync(userId));

    public async Task<UserProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest req, CancellationToken ct)
    {
        var user = await RequireUserAsync(userId);
        user.FullName = req.FullName.Trim();
        // A changed number has to be verified again; a verified one is kept as Firebase wrote it.
        if (!SameNumber(req.PhoneNumber, user.PhoneNumber))
        {
            user.PhoneNumber = req.PhoneNumber.Trim();
            user.PhoneNumberConfirmed = false;
        }

        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) throw IdentityFailure(result, "profile");
        return await ProfileAsync(user);
    }

    /// <summary>
    /// Marks the caller's phone number as verified. Firebase sent the SMS code and linked the number to the Firebase
    /// user; its ID token carries the number. Only that number can then be shared with another person.
    /// </summary>
    public async Task<UserProfileDto> VerifyPhoneAsync(Guid userId, VerifyPhoneRequest req, CancellationToken ct)
    {
        var user = await RequireUserAsync(userId);
        var identity = await VerifyOwnIdentityAsync(user, req.IdToken, ct);
        if (string.IsNullOrWhiteSpace(identity.PhoneNumber))
            throw AppException.Validation(nameof(req.IdToken), "This sign-in has no confirmed phone number yet.");
        user.PhoneNumber = identity.PhoneNumber;
        user.PhoneNumberConfirmed = true;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) throw IdentityFailure(result, "profile");
        audit.Record(userId, "account.phone_verified", "User", userId.ToString());
        await db.SaveChangesAsync(ct);
        return await ProfileAsync(user);
    }

    private static bool SameNumber(string? a, string? b) =>
        a is not null && b is not null && new string(a.Where(char.IsDigit).ToArray()) == new string(b.Where(char.IsDigit).ToArray());

    /// <summary>
    /// Deletes the caller's account. The client proves it is really the account holder by signing in to Firebase again
    /// just before, and sends that fresh ID token. The Firebase user itself is then deleted by the client.
    /// </summary>
    public async Task DeleteOwnAccountAsync(Guid userId, DeleteAccountRequest req, CancellationToken ct)
    {
        var user = await RequireUserAsync(userId);
        var identity = await VerifyOwnIdentityAsync(user, req.IdToken, ct);
        var age = clock.GetUtcNow() - identity.AuthTime;
        if (age > TimeSpan.FromMinutes(Math.Max(1, firebaseOptions.Value.RecentSignInMinutes)))
            throw new AppException(403, "recent_sign_in_required", "For your safety, sign in again to confirm it is you, then delete the account.");

        await deletion.DeleteAccountAsync(user.Id, user.Id, "in_app", ct);
    }

    /// <summary>Checks a Firebase ID token and that it belongs to this account.</summary>
    private async Task<FirebaseIdentity> VerifyOwnIdentityAsync(ApplicationUser user, string idToken, CancellationToken ct)
    {
        FirebaseIdentity identity;
        try
        {
            identity = await firebase.VerifyAsync(idToken, ct);
        }
        catch (AppException e) when (e.StatusCode == 401)
        {
            // The FindBack session is fine; only the confirming sign-in is not. A 401 here would make clients end the session.
            throw AppException.Validation("IdToken", "Your sign-in could not be confirmed. Sign in again and retry.");
        }

        var owner = await users.FindByLoginAsync(FirebaseProvider, identity.Uid);
        if (owner?.Id != user.Id)
            throw AppException.Validation("IdToken", "That sign-in belongs to a different account.");
        return identity;
    }

    private async Task<AuthResult> IssueAsync(ApplicationUser user, CancellationToken ct, RefreshToken? replacing = null)
    {
        var roles = (await users.GetRolesAsync(user)).ToList();
        var access = accessTokens.Create(user, roles);
        var now = clock.GetUtcNow().UtcDateTime;
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var refresh = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = hasher.Hash("refresh", raw),
            CreatedAt = now,
            ExpiresAt = now.AddDays(jwtOptions.Value.RefreshTokenDays)
        };
        db.RefreshTokens.Add(refresh);
        if (replacing is not null) replacing.ReplacedById = refresh.Id;
        await db.SaveChangesAsync(ct);
        return new AuthResult(access.Token, access.ExpiresAt, raw, refresh.ExpiresAt, ToProfile(user, roles));
    }

    private async Task RevokeAllAsync(Guid userId, DateTime now, CancellationToken ct)
    {
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = now;
    }

    private async Task<ApplicationUser> RequireUserAsync(Guid userId) =>
        await users.FindByIdAsync(userId.ToString()) is { AccountState: not AccountState.Deleted } u
            ? u
            : throw AppException.NotFound("The account");

    private async Task<UserProfileDto> ProfileAsync(ApplicationUser user) => ToProfile(user, (await users.GetRolesAsync(user)).ToList());

    private static UserProfileDto ToProfile(ApplicationUser u, IReadOnlyList<string> roles) =>
        new(u.Id, u.FullName, u.Email!, u.PhoneNumber, u.PhoneNumberConfirmed, u.EmailConfirmed, u.AccountState, roles, u.CreatedAt);

    private static AppException IdentityFailure(IdentityResult result, string field) =>
        new(400, "validation_failed", "One or more fields are invalid.",
            new Dictionary<string, string[]> { [field] = result.Errors.Select(e => e.Description).ToArray() });
}
