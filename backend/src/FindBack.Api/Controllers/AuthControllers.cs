using FindBack.Api.Infrastructure;
using FindBack.Application.Auth;
using FindBack.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace FindBack.Api.Controllers;

/// <summary>
/// Sign-in through Firebase Authentication, session refresh and sign-out (FR-01–FR-03). Registration, email
/// verification and password reset happen in Firebase. The sign-in exchange requires a solved proof-of-work bot
/// check (header X-FindBack-Proof; see GET /api/challenge).
/// </summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController(AuthService auth, IOptions<SecurityOptions> security) : ControllerBase
{
    /// <summary>Current privacy-notice version that a new account must accept.</summary>
    [HttpGet("consent")]
    [AllowAnonymous]
    public object Consent() => new { version = security.Value.CurrentConsentVersion };

    /// <summary>
    /// Exchanges a Firebase ID token (from email/password, Google, Facebook or phone sign-in) for a FindBack session.
    /// The first sign-in of a new person answers 409 <c>registration_required</c> until the name, phone number and
    /// privacy consent are sent along with the token. 403 <c>email_required</c> or <c>email_not_verified</c> mean the
    /// Firebase user needs a confirmed email address first.
    /// </summary>
    [HttpPost("firebase")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [RequireProofOfWork]
    public async Task<AuthResult> Firebase(FirebaseSignInRequest req, CancellationToken ct) =>
        WebSession.Apply(HttpContext, await auth.FirebaseSignInAsync(req, ct));

    /// <summary>Rotates the session. Native clients send the refresh token in the body; the web app relies on its HttpOnly cookie.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("refresh")]
    public async Task<AuthResult> Refresh(RefreshRequest req, CancellationToken ct)
    {
        var token = WebSession.ReadRefreshToken(Request, req.RefreshToken);
        if (string.IsNullOrWhiteSpace(token))
            throw AppException.Unauthorized("invalid_refresh_token", "Your session has ended. Please sign in again.");
        try
        {
            return WebSession.Apply(HttpContext, await auth.RefreshAsync(token, ct));
        }
        catch (AppException e) when (e.StatusCode == 401)
        {
            WebSession.Clear(HttpContext);
            throw;
        }
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(LogoutRequest req, [FromServices] ICurrentUser user, CancellationToken ct)
    {
        await auth.LogoutAsync(user.UserId, req with { RefreshToken = WebSession.ReadRefreshToken(Request, req.RefreshToken) }, ct);
        WebSession.Clear(HttpContext);
        return NoContent();
    }
}

/// <summary>Profile and in-app account deletion.</summary>
[ApiController]
[Route("api/account")]
[Produces("application/json")]
public sealed class AccountController(AuthService auth, ICurrentUser user) : ControllerBase
{
    [HttpGet]
    public Task<UserProfileDto> Get() => auth.GetProfileAsync(user.UserId);

    [HttpPut]
    public Task<UserProfileDto> Update(UpdateProfileRequest req, CancellationToken ct) => auth.UpdateProfileAsync(user.UserId, req, ct);

    /// <summary>Marks the phone number that Firebase linked to the caller's sign-in as verified.</summary>
    [HttpPost("phone/verify")]
    [EnableRateLimiting("auth")]
    public Task<UserProfileDto> VerifyPhone(VerifyPhoneRequest req, CancellationToken ct) => auth.VerifyPhoneAsync(user.UserId, req, ct);

    /// <summary>Deletes the caller's account. Needs a Firebase ID token from a sign-in made in the last few minutes.</summary>
    [HttpPost("delete")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Delete(DeleteAccountRequest req, CancellationToken ct)
    {
        await auth.DeleteOwnAccountAsync(user.UserId, req, ct);
        WebSession.Clear(HttpContext);
        return NoContent();
    }
}
