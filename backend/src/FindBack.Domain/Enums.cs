namespace FindBack.Domain;

public static class Roles
{
    public const string User = "User";
    public const string Admin = "Admin";
}

public enum AccountState
{
    /// <summary>Registered but email not yet verified; may sign in only to complete verification.</summary>
    PendingVerification = 0,
    Active = 1,
    /// <summary>Deactivated by an administrator; cannot sign in.</summary>
    Deactivated = 2,
    /// <summary>Account deleted and personal data anonymised.</summary>
    Deleted = 3
}

public enum ItemType
{
    Lost = 0,
    Found = 1
}

/// <summary>Fixed identifiers of the seeded ReportStatus reference rows.</summary>
public enum ReportStatusCode
{
    Active = 1,
    Matched = 2,
    Claimed = 3,
    Recovered = 4,
    Withdrawn = 5,
    Removed = 6
}

public static class ReportStatuses
{
    /// <summary>Statuses whose reports appear in public search and take part in matching.</summary>
    public static readonly ReportStatusCode[] Open = [ReportStatusCode.Active, ReportStatusCode.Matched, ReportStatusCode.Claimed];

    public static bool IsOpen(ReportStatusCode s) => s is ReportStatusCode.Active or ReportStatusCode.Matched or ReportStatusCode.Claimed;
}

public enum ContactMethod
{
    Email = 0,
    Phone = 1,
    EmailOrPhone = 2,
    /// <summary>Share nothing; the two people write to each other in FindBack.</summary>
    InApp = 3
}

public enum HoldingArrangement
{
    WithFinder = 0,
    HandedToOffice = 1,
    HandedToSecurity = 2,
    Other = 3
}

public enum IdentifierType
{
    SerialNumber = 0,
    Imei = 1,
    DocumentNumber = 2,
    Other = 3
}

public enum MatchState
{
    /// <summary>Candidate suggestion awaiting responses.</summary>
    Suggested = 0,
    /// <summary>Both parties confirmed the candidate as plausible (still not proof of ownership).</summary>
    Confirmed = 1,
    /// <summary>Dismissed by at least one party.</summary>
    Dismissed = 2,
    /// <summary>No longer valid because a report changed, closed or was deleted.</summary>
    Invalidated = 3
}

public enum MatchResponse
{
    Pending = 0,
    Confirmed = 1,
    Dismissed = 2
}

public enum ClaimStatus
{
    Pending = 0,
    Accepted = 1,
    Rejected = 2,
    Withdrawn = 3,
    /// <summary>Closed automatically because the report closed or was removed.</summary>
    Cancelled = 4
}

/// <summary>How the number a claimant gave compares with the one on the found report. The claimant is never told.</summary>
public enum IdentifierCheck
{
    NotAsked = 0,
    /// <summary>Asked for, but the claimant did not give one.</summary>
    NotGiven = 1,
    /// <summary>The claimant gave a number, but the finder put none on the report.</summary>
    NothingToCompare = 2,
    Match = 3,
    NoMatch = 4
}

public enum FlagReason
{
    Inaccurate = 0,
    Offensive = 1,
    Fraudulent = 2,
    UnsafeImage = 3,
    Other = 4
}

public enum FlagReviewStatus
{
    Pending = 0,
    Upheld = 1,
    Dismissed = 2
}

public enum NotificationType
{
    CandidateMatch = 0,
    MatchResponse = 1,
    ClaimSubmitted = 2,
    ClaimAccepted = 3,
    ClaimRejected = 4,
    ReportStatusChanged = 5,
    ReportModerated = 6,
    AccountNotice = 7,
    ClaimMessage = 8
}

public enum JobStatus
{
    Pending = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3
}

public enum OneTimeCodePurpose
{
    EmailVerification = 0,
    PasswordReset = 1,
    ExternalAccountDeletion = 2,
    Handover = 3
}
