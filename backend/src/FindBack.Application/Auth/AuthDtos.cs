using System.ComponentModel.DataAnnotations;
using FindBack.Domain;

namespace FindBack.Application.Auth;

/// <summary>
/// Exchanges a Firebase ID token for a FindBack session. The registration fields are needed only the first time a
/// Firebase identity signs in (the API answers <c>registration_required</c> until they are sent).
/// </summary>
public sealed record FirebaseSignInRequest
{
    [Required, StringLength(4096, MinimumLength = 20)]
    public string IdToken { get; init; } = string.Empty;

    [StringLength(100, MinimumLength = 2)]
    public string? FullName { get; init; }

    [StringLength(32, MinimumLength = 6)]
    [RegularExpression(PhoneRules.Pattern, ErrorMessage = PhoneRules.Message)]
    public string? PhoneNumber { get; init; }

    /// <summary>User must explicitly accept the privacy and purpose notice (proposal §7.4) when the account is created.</summary>
    public bool AcceptPrivacyNotice { get; init; }

    [StringLength(40)]
    public string? ConsentVersion { get; init; }
}

public static class PhoneRules
{
    public const string Pattern = @"^\+?[0-9 ()\-]{6,32}$";
    public const string Message = "Enter a valid phone number (digits, spaces, +, -, brackets).";
}

public sealed record RefreshRequest
{
    /// <summary>Required for native clients; the web app sends it as an HttpOnly cookie instead.</summary>
    [StringLength(200)] public string? RefreshToken { get; init; }
}

public sealed record LogoutRequest
{
    [StringLength(200)] public string? RefreshToken { get; init; }
    /// <summary>Revoke every session of this user (all devices).</summary>
    public bool AllDevices { get; init; }
}

public sealed record UpdateProfileRequest
{
    [Required, StringLength(100, MinimumLength = 2)] public string FullName { get; init; } = string.Empty;

    [Required, StringLength(32, MinimumLength = 6)]
    [RegularExpression(PhoneRules.Pattern, ErrorMessage = PhoneRules.Message)]
    public string PhoneNumber { get; init; } = string.Empty;
}

/// <summary>Deleting the account needs a Firebase ID token from a sign-in made in the last few minutes.</summary>
public sealed record DeleteAccountRequest
{
    [Required, StringLength(4096, MinimumLength = 20)] public string IdToken { get; init; } = string.Empty;
}

/// <summary>Proof of a phone number: an ID token of the caller's own Firebase user after Firebase linked the number by SMS code.</summary>
public sealed record VerifyPhoneRequest
{
    [Required, StringLength(4096, MinimumLength = 20)] public string IdToken { get; init; } = string.Empty;
}

public sealed record UserProfileDto(
    Guid Id, string FullName, string Email, string? PhoneNumber, bool PhoneVerified, bool EmailVerified, AccountState AccountState,
    IReadOnlyList<string> Roles, DateTime CreatedAt);

public sealed record AuthResult(
    string AccessToken, DateTime AccessTokenExpiresAt, string RefreshToken, DateTime RefreshTokenExpiresAt, UserProfileDto User);

public sealed record AccessToken(string Token, DateTime ExpiresAt);

/// <summary>Creates signed, expiring JWT access tokens (implemented in Infrastructure).</summary>
public interface IAccessTokenFactory
{
    AccessToken Create(ApplicationUser user, IReadOnlyList<string> roles);
}

/// <summary>The verified content of a Firebase ID token.</summary>
/// <param name="Uid">Firebase user ID (the token subject).</param>
/// <param name="SignInProvider">How the person signed in: <c>password</c>, <c>google.com</c>, <c>facebook.com</c>, <c>phone</c>…</param>
/// <param name="AuthTime">When the person last actually signed in (not when the token was refreshed).</param>
public sealed record FirebaseIdentity(
    string Uid, string? Email, bool EmailVerified, string? PhoneNumber, string? Name, string? SignInProvider, DateTimeOffset AuthTime);

/// <summary>Checks a Firebase ID token's signature, issuer, audience and lifetime (implemented in the API host).</summary>
public interface IFirebaseTokenVerifier
{
    /// <exception cref="Common.AppException">401 <c>invalid_firebase_token</c> when the token is not acceptable.</exception>
    Task<FirebaseIdentity> VerifyAsync(string idToken, CancellationToken ct);
}
