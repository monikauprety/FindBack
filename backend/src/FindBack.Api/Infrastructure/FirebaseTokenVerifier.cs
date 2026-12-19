using System.Text.Json;
using FindBack.Application.Auth;
using FindBack.Application.Common;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace FindBack.Api.Infrastructure;

/// <summary>
/// Verifies Firebase Authentication ID tokens the way the Firebase Admin SDK does, without needing a service-account
/// key: RS256 signature against Google's published keys (fetched from the project's OpenID configuration and cached),
/// issuer <c>https://securetoken.google.com/{projectId}</c>, audience <c>{projectId}</c>, a lifetime that has not
/// ended, a non-empty subject and a sign-in time that is not in the future.
/// </summary>
public sealed class FirebaseTokenVerifier : IFirebaseTokenVerifier
{
    private static readonly TimeSpan Skew = TimeSpan.FromMinutes(1);
    private readonly string _projectId;
    private readonly ConfigurationManager<OpenIdConnectConfiguration>? _keys;
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };
    private readonly TimeProvider _clock;
    private readonly ILogger<FirebaseTokenVerifier> _logger;

    public FirebaseTokenVerifier(IOptions<FirebaseOptions> options, TimeProvider clock, ILogger<FirebaseTokenVerifier> logger)
    {
        _projectId = options.Value.ProjectId.Trim();
        _clock = clock;
        _logger = logger;
        if (_projectId.Length > 0)
            _keys = new ConfigurationManager<OpenIdConnectConfiguration>(
                $"https://securetoken.google.com/{Uri.EscapeDataString(_projectId)}/.well-known/openid-configuration",
                new OpenIdConnectConfigurationRetriever(),
                new HttpDocumentRetriever { RequireHttps = true });
    }

    private static AppException Invalid() =>
        AppException.Unauthorized("invalid_firebase_token", "Your sign-in could not be confirmed. Please sign in again.");

    public async Task<FirebaseIdentity> VerifyAsync(string idToken, CancellationToken ct)
    {
        if (_keys is null)
            throw new AppException(503, "firebase_not_configured", "Sign-in is not set up on this server yet (Firebase:ProjectId is missing).");
        // Reject anything that is not even a JWT before touching the network.
        if (string.IsNullOrWhiteSpace(idToken) || !_handler.CanReadToken(idToken)) throw Invalid();

        OpenIdConnectConfiguration config;
        try
        {
            config = await _keys.GetConfigurationAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.LogError(e, "Could not load the Firebase token signing keys.");
            throw new AppException(503, "firebase_unavailable", "Sign-in could not be checked right now. Please try again in a moment.");
        }

        var result = await _handler.ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = $"https://securetoken.google.com/{_projectId}",
            ValidateAudience = true,
            ValidAudience = _projectId,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = config.SigningKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = Skew
        });

        if (!result.IsValid || result.SecurityToken is not JsonWebToken jwt)
        {
            // Google rotates its keys; an unknown key id means the cached set may be stale.
            if (result.Exception is SecurityTokenSignatureKeyNotFoundException) _keys.RequestRefresh();
            _logger.LogInformation("Rejected a Firebase ID token: {Reason}", result.Exception?.GetType().Name ?? "unknown");
            throw Invalid();
        }

        return Read(jwt, _clock.GetUtcNow());
    }

    /// <summary>Reads the claims FindBack uses from an already validated token.</summary>
    internal static FirebaseIdentity Read(JsonWebToken jwt, DateTimeOffset now)
    {
        using var payload = JsonDocument.Parse(Base64UrlEncoder.Decode(jwt.EncodedPayload));
        var root = payload.RootElement;

        var uid = Str(root, "sub");
        if (string.IsNullOrEmpty(uid) || uid.Length > 128) throw Invalid();

        if (!root.TryGetProperty("auth_time", out var authTimeEl) || authTimeEl.ValueKind != JsonValueKind.Number) throw Invalid();
        var authTime = DateTimeOffset.FromUnixTimeSeconds(authTimeEl.GetInt64());
        if (authTime > now + Skew) throw Invalid();

        string? provider = null;
        if (root.TryGetProperty("firebase", out var fb) && fb.ValueKind == JsonValueKind.Object) provider = Str(fb, "sign_in_provider");

        return new FirebaseIdentity(
            uid,
            Str(root, "email"),
            root.TryGetProperty("email_verified", out var ev) && ev.ValueKind == JsonValueKind.True,
            Str(root, "phone_number"),
            Str(root, "name"),
            provider,
            authTime);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString() : null;
}
