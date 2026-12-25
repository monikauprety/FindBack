using FindBack.Application.Common;
using FindBack.Domain;

namespace FindBack.Application.Claims;

public enum ClaimEligibility
{
    Allowed,
    AlreadyOpen,
    AttemptsUsed,
    CoolingDown
}

/// <summary>
/// Decides whether someone may claim a report (again). Every rejection tells the claimant that their answer was
/// wrong, so unlimited retries would let them guess the finder's private detail.
/// </summary>
public static class ClaimPolicy
{
    public static (ClaimEligibility Result, DateTime? RetryAt) Check(IReadOnlyCollection<Claim> earlier, AbuseOptions options, DateTime now)
    {
        if (earlier.Any(c => c.Status is ClaimStatus.Pending or ClaimStatus.Accepted)) return (ClaimEligibility.AlreadyOpen, null);
        if (earlier.Any(c => c.IsFraudulent)) return (ClaimEligibility.AttemptsUsed, null);
        // Cancelled claims ended because the report closed, not because of anything the claimant did.
        if (earlier.Count(c => c.Status != ClaimStatus.Cancelled) >= options.MaxClaimAttemptsPerReport) return (ClaimEligibility.AttemptsUsed, null);
        var lastRejection = earlier.Where(c => c.Status == ClaimStatus.Rejected).Max(c => c.RespondedAt);
        var retryAt = lastRejection?.AddHours(options.ClaimRetryCooldownHours);
        return retryAt > now ? (ClaimEligibility.CoolingDown, retryAt) : (ClaimEligibility.Allowed, null);
    }
}
