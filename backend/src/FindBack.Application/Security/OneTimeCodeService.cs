using System.Security.Cryptography;
using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Security;

/// <summary>
/// Issues and verifies short-lived, single-use codes for email verification and password reset, and long tokens
/// for the external account-deletion link. Codes are stored only as keyed hashes, expire, and are invalidated
/// after a bounded number of failed attempts (in addition to per-IP rate limiting at the API).
/// </summary>
public sealed class OneTimeCodeService(IAppDbContext db, SecretHasher hasher, IOptions<SecurityOptions> options, TimeProvider clock)
{
    private readonly SecurityOptions _options = options.Value;

    /// <summary>Creates a new 6-digit code (or a long URL-safe token) and invalidates earlier unused ones.</summary>
    public async Task<string> IssueAsync(Guid userId, OneTimeCodePurpose purpose, bool longToken = false, string? subject = null, int? minutes = null, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var previous = await db.OneTimeCodes
            .Where(c => c.UserId == userId && c.Purpose == purpose && c.Subject == subject && c.ConsumedAt == null)
            .ToListAsync(ct);
        foreach (var p in previous) p.ConsumedAt = now;

        var code = longToken
            ? Base64Url(RandomNumberGenerator.GetBytes(32))
            : RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

        db.OneTimeCodes.Add(new OneTimeCode
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Purpose = purpose,
            Subject = subject,
            CodeHash = hasher.Hash("otc:" + purpose, code),
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(minutes ?? (longToken ? 24 * 60 : _options.OneTimeCodeMinutes))
        });
        await db.SaveChangesAsync(ct);
        return code;
    }

    /// <summary>Verifies and consumes a code for a user. Returns false for wrong, expired, used or exhausted codes.</summary>
    public async Task<bool> VerifyAsync(Guid userId, OneTimeCodePurpose purpose, string code, string? subject = null, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var max = _options.OneTimeCodeMaxAttempts;
        var entry = await db.OneTimeCodes.AsNoTracking()
            .Where(c => c.UserId == userId && c.Purpose == purpose && c.Subject == subject && c.ConsumedAt == null)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new { c.Id, c.CodeHash, c.ExpiresAt, c.FailedAttempts })
            .FirstOrDefaultAsync(ct);
        if (entry is null || entry.ExpiresAt < now || entry.FailedAttempts >= max) return false;

        // Both outcomes are single conditional UPDATEs, so parallel requests can neither use one code twice nor
        // get more than the allowed number of wrong guesses counted against it.
        var hash = hasher.Hash("otc:" + purpose, (code ?? string.Empty).Trim());
        if (!SecretHasher.FixedTimeEquals(hash, entry.CodeHash))
        {
            await db.OneTimeCodes
                .Where(c => c.Id == entry.Id && c.ConsumedAt == null && c.FailedAttempts < max)
                .ExecuteUpdateAsync(u => u.SetProperty(c => c.FailedAttempts, c => c.FailedAttempts + 1), ct);
            return false;
        }

        return await db.OneTimeCodes
            .Where(c => c.Id == entry.Id && c.ConsumedAt == null && c.FailedAttempts < max)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.ConsumedAt, now), ct) == 1;
    }

    /// <summary>Looks up the owner of a long token (used by the external deletion link, which carries no user id).</summary>
    public async Task<Guid?> ConsumeLongTokenAsync(OneTimeCodePurpose purpose, string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = hasher.Hash("otc:" + purpose, token.Trim());
        var entry = await db.OneTimeCodes.FirstOrDefaultAsync(c => c.Purpose == purpose && c.CodeHash == hash, ct);
        if (entry is null || entry.ConsumedAt != null || entry.ExpiresAt < now) return null;
        entry.ConsumedAt = now;
        await db.SaveChangesAsync(ct);
        return entry.UserId;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
