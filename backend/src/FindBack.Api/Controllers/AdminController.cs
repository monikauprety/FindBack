using FindBack.Api.Infrastructure;
using FindBack.Application.Admin;
using FindBack.Application.Common;
using FindBack.Application.Reports;
using FindBack.Application.Services;
using FindBack.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FindBack.Api.Controllers;

/// <summary>
/// Administration and moderation (FR-17). Every endpoint requires the Admin role, enforced on the server.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = "Admin")]
[Produces("application/json")]
public sealed class AdminController(AdminService admin, CatalogService catalog, ReportService reports, ICurrentUser user) : ControllerBase
{
    [HttpGet("stats")]
    public Task<StatsDto> Stats(CancellationToken ct) => admin.StatsAsync(ct);

    // Users
    [HttpGet("users")]
    public Task<PagedResult<AdminUserDto>> Users([FromQuery] string? q, [FromQuery] AccountState? state, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        admin.UsersAsync(q, state, page, pageSize, ct);

    [HttpPost("users/{id:guid}/deactivate")]
    public async Task<IActionResult> Deactivate(Guid id, ReasonRequest req, CancellationToken ct)
    {
        await admin.DeactivateUserAsync(user.UserId, id, req.Reason, ct);
        return NoContent();
    }

    /// <summary>Removes all open reports and cancels all open claims of one user.</summary>
    [HttpPost("users/{id:guid}/remove-content")]
    public async Task<IActionResult> RemoveUserContent(Guid id, ReasonRequest req, CancellationToken ct)
    {
        await admin.RemoveUserContentAsync(user.UserId, id, req.Reason, ct);
        return NoContent();
    }

    [HttpPost("users/{id:guid}/reactivate")]
    public async Task<IActionResult> Reactivate(Guid id, CancellationToken ct)
    {
        await admin.ReactivateUserAsync(user.UserId, id, ct);
        return NoContent();
    }

    /// <summary>Deletes an account on the user's verified request received via support.</summary>
    [HttpPost("users/{id:guid}/delete")]
    public async Task<IActionResult> DeleteUser(Guid id, CancellationToken ct)
    {
        await admin.DeleteUserAsync(user.UserId, id, ct);
        return NoContent();
    }

    // Reports & images
    [HttpGet("reports")]
    public Task<PagedResult<AdminReportDto>> Reports([FromQuery] ItemType? type, [FromQuery] ReportStatusCode? status, [FromQuery] string? q,
        [FromQuery] bool flaggedOnly, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        admin.ReportsAsync(type, status, q, flaggedOnly, page, pageSize, ct);

    [HttpGet("reports/{type}/{id:int}")]
    public Task<ReportDetailDto> Report(string type, int id, CancellationToken ct) =>
        reports.GetAsync(RouteTypes.Parse(type), id, user.UserId, viewerIsAdmin: true, ct);

    [HttpGet("reports/{type}/{id:int}/history")]
    public Task<IReadOnlyList<StatusHistoryDto>> ReportHistory(string type, int id, CancellationToken ct) =>
        reports.HistoryAsync(RouteTypes.Parse(type), id, user.UserId, isAdmin: true, ct);

    [HttpPost("reports/{type}/{id:int}/remove")]
    public async Task<IActionResult> RemoveReport(string type, int id, ReasonRequest req, CancellationToken ct)
    {
        await admin.RemoveReportAsync(user.UserId, RouteTypes.Parse(type), id, req.Reason, ct);
        return NoContent();
    }

    [HttpPost("reports/{type}/{id:int}/restore")]
    public async Task<IActionResult> RestoreReport(string type, int id, CancellationToken ct)
    {
        await admin.RestoreReportAsync(user.UserId, RouteTypes.Parse(type), id, ct);
        return NoContent();
    }

    [HttpPost("images/{id:guid}/remove")]
    public async Task<IActionResult> RemoveImage(Guid id, ReasonRequest req, CancellationToken ct)
    {
        await admin.RemoveImageAsync(user.UserId, id, req.Reason, ct);
        return NoContent();
    }

    // Categories & places
    [HttpGet("categories")]
    public Task<IReadOnlyList<CategoryDto>> Categories(CancellationToken ct) => catalog.CategoriesAsync(true, ct);

    [HttpPost("categories")]
    public Task<CategoryDto> CreateCategory(CategoryUpsertRequest req, CancellationToken ct) => admin.UpsertCategoryAsync(user.UserId, null, req, ct);

    [HttpPut("categories/{id:int}")]
    public Task<CategoryDto> UpdateCategory(int id, CategoryUpsertRequest req, CancellationToken ct) => admin.UpsertCategoryAsync(user.UserId, id, req, ct);

    [HttpGet("places")]
    public Task<IReadOnlyList<LocationDto>> Places(CancellationToken ct) => admin.CuratedPlacesAsync(ct);

    [HttpPost("places")]
    public Task<LocationDto> CreatePlace(LocationUpsertRequest req, CancellationToken ct) => admin.UpsertPlaceAsync(user.UserId, null, req, ct);

    [HttpPut("places/{id:int}")]
    public Task<LocationDto> UpdatePlace(int id, LocationUpsertRequest req, CancellationToken ct) => admin.UpsertPlaceAsync(user.UserId, id, req, ct);

    // Claims
    [HttpGet("claims")]
    public Task<PagedResult<AdminClaimDto>> Claims([FromQuery] ClaimStatus? status, [FromQuery] bool reportedOnly, [FromQuery] bool fraudulentOnly,
        [FromQuery] Guid? claimantId, [FromQuery] ItemType? itemType, [FromQuery] int? itemId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        admin.ClaimsAsync(status, reportedOnly, fraudulentOnly, claimantId, itemType, itemId, page, pageSize, ct);

    /// <summary>The conversation of a claim that was reported to the moderators. Each read is audited.</summary>
    [HttpGet("claims/{id:int}/messages")]
    public Task<IReadOnlyList<AdminClaimMessageDto>> ClaimMessages(int id, CancellationToken ct) => admin.ClaimMessagesAsync(user.UserId, id, ct);

    /// <summary>Marks a claim as fraudulent (which ends it) or clears it.</summary>
    [HttpPost("claims/{id:int}/review")]
    public async Task<IActionResult> ReviewClaim(int id, ClaimReviewRequest req, CancellationToken ct)
    {
        await admin.ReviewClaimAsync(user.UserId, id, req, ct);
        return NoContent();
    }

    // Flags
    [HttpGet("flags")]
    public Task<PagedResult<AdminFlagDto>> Flags([FromQuery] FlagReviewStatus? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        admin.FlagsAsync(status, page, pageSize, ct);

    [HttpPost("flags/{id:int}/review")]
    public async Task<IActionResult> ReviewFlag(int id, FlagReviewRequest req, CancellationToken ct)
    {
        await admin.ReviewFlagAsync(user.UserId, id, req, ct);
        return NoContent();
    }

    // Audit & jobs
    [HttpGet("audit")]
    public Task<PagedResult<AuditLogDto>> Audit([FromQuery] string? action, [FromQuery] string? entityType, [FromQuery] string? entityId,
        [FromQuery] Guid? actorId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        admin.AuditAsync(action, entityType, entityId, actorId, page, pageSize, ct);

    [HttpGet("jobs")]
    public Task<PagedResult<JobDto>> Jobs([FromQuery] JobStatus? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        admin.JobsAsync(status, page, pageSize, ct);

    [HttpPost("jobs/{id:long}/retry")]
    public async Task<IActionResult> RetryJob(long id, CancellationToken ct)
    {
        await admin.RetryJobAsync(user.UserId, id, ct);
        return NoContent();
    }

    // Matching configuration
    [HttpGet("matching-settings")]
    public Task<MatchingSettingsDto> MatchingSettings(CancellationToken ct) => admin.MatchingSettingsAsync(ct);

    /// <summary>Updates weights/threshold (weights must sum to 1) and schedules recomputation of all candidates.</summary>
    [HttpPut("matching-settings")]
    public Task<MatchingSettingsDto> UpdateMatchingSettings(MatchingSettingsDto req, CancellationToken ct) => admin.UpdateMatchingSettingsAsync(user.UserId, req, ct);
}
