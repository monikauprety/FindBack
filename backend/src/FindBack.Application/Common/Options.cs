namespace FindBack.Application.Common;

public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "findback-api";
    public string Audience { get; set; } = "findback-clients";
    /// <summary>HMAC-SHA256 signing key (≥ 32 bytes). Supplied by environment/secret store; never committed.</summary>
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
}

/// <summary>
/// Firebase Authentication is the identity provider: the apps sign people in with Firebase and exchange the Firebase
/// ID token for a FindBack session. Only the project ID is needed; tokens are checked against Google's public keys.
/// </summary>
public sealed class FirebaseOptions
{
    public const string Section = "Firebase";
    /// <summary>Firebase project ID (the token audience), e.g. <c>find-back-app</c>.</summary>
    public string ProjectId { get; set; } = string.Empty;
    /// <summary>How recent a sign-in must be to confirm a destructive action such as deleting the account.</summary>
    public int RecentSignInMinutes { get; set; } = 5;
}

public sealed class SecurityOptions
{
    public const string Section = "Security";
    /// <summary>Secret key for HMAC of unique identifiers (serial/IMEI/document numbers). Never committed.</summary>
    public string IdentifierHmacKey { get; set; } = string.Empty;
    public int OneTimeCodeMinutes { get; set; } = 30;
    public int OneTimeCodeMaxAttempts { get; set; } = 5;
    /// <summary>
    /// Seconds during which a just-rotated refresh token is still honoured. Covers two browser tabs or a retried
    /// request refreshing at the same moment; reuse after this window is treated as theft and ends every session.
    /// </summary>
    public int RefreshReuseGraceSeconds { get; set; } = 30;
    /// <summary>Version string of the registration privacy/purpose notice that users must accept.</summary>
    public string CurrentConsentVersion { get; set; } = "2026-12-draft";
}

/// <summary>Limits that make the claim question hard to guess and mass posting unprofitable. Tune per deployment.</summary>
public sealed class AbuseOptions
{
    public const string Section = "Abuse";
    /// <summary>Claims one person may ever make on one report (the first one plus retries).</summary>
    public int MaxClaimAttemptsPerReport { get; set; } = 2;
    /// <summary>Wait after a rejection before the same person may claim the same report again.</summary>
    public int ClaimRetryCooldownHours { get; set; } = 24;
    public int MaxPendingClaimsPerUser { get; set; } = 5;
    /// <summary>Days that contact details stay available after the report is marked recovered.</summary>
    public int ContactSharingDaysAfterRecovery { get; set; } = 14;
    public int MaxOpenReportsPerUser { get; set; } = 20;
    /// <summary>Reports created per user in 24 hours, including ones deleted since.</summary>
    public int MaxReportsPerDay { get; set; } = 10;
    /// <summary>Word overlap (Jaccard, 0 to 1) from which two open reports of one user count as duplicates.</summary>
    public double DuplicateSimilarity { get; set; } = 0.85;
    /// <summary>Match alerts per report in 24 hours. Further matches are still listed on the desk.</summary>
    public int MaxMatchAlertsPerReportPerDay { get; set; } = 5;
    /// <summary>Different users whose pending flags hide a report until a moderator reviews it.</summary>
    public int FlagsToHide { get; set; } = 3;
    /// <summary>For this long a new account has the lower limits below. 0 switches them off.</summary>
    public int ProbationHours { get; set; } = 24;
    public int ProbationMaxReportsPerDay { get; set; } = 3;
    public int ProbationMaxPendingClaims { get; set; } = 2;
    /// <summary>Messages one person can send on one claim in 24 hours.</summary>
    public int MaxMessagesPerClaimPerDay { get; set; } = 50;
    public int HandoverCodeMinutes { get; set; } = 60;

    public bool OnProbation(DateTime accountCreated, DateTime now) => now < accountCreated.AddHours(ProbationHours);
}

public sealed class ImageOptions
{
    public const string Section = "Images";
    public long MaxBytes { get; set; } = 5 * 1024 * 1024;
    public int MaxImagesPerReport { get; set; } = 6;
}

public sealed class RetentionOptions
{
    public const string Section = "Retention";
    /// <summary>
    /// Days after closure (recovered/withdrawn/removed) after which a report is anonymised. Null disables the purge.
    /// OWNER DECISION: no legally mandated period has been assumed.
    /// </summary>
    public int? ClosedReportRetentionDays { get; set; }
    /// <summary>Days after which an account that never confirmed its email is removed, freeing the address. Null disables it.</summary>
    public int? UnverifiedAccountDays { get; set; } = 7;
    /// <summary>Days to keep read notifications. Null disables the purge.</summary>
    public int? ReadNotificationRetentionDays { get; set; } = 180;
    /// <summary>Days to keep succeeded background jobs.</summary>
    public int SucceededJobRetentionDays { get; set; } = 14;
}

public sealed class AppUrlOptions
{
    public const string Section = "App";
    /// <summary>Public base URL of the API, used in emails and the external deletion page (e.g. https://api.example.org).</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5080";
    /// <summary>Name shown in emails and the deletion page; keep it the same everywhere the service is named.</summary>
    public string ProductName { get; set; } = "FindBack";
    /// <summary>Support contact shown on public pages. OWNER DECISION: placeholder until configured.</summary>
    public string SupportContact { get; set; } = "support contact not configured";
}
