using FindBack.Application.Claims;
using FindBack.Application.Common;
using FindBack.Application.Matches;
using FindBack.Application.Reports;
using FindBack.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FindBack.Api.Controllers;

[ApiController]
[Route("api/matches")]
[Produces("application/json")]
public sealed class MatchesController(MatchingService matches, ICurrentUser user) : ControllerBase
{
    /// <summary>All active candidate matches across the caller's reports.</summary>
    [HttpGet]
    public Task<IReadOnlyList<MatchDto>> Mine(CancellationToken ct) => matches.ForUserAsync(user.UserId, ct);

    /// <summary>Confirm (plausible) or dismiss a candidate. Confirmation never establishes ownership.</summary>
    [HttpPost("{id:int}/respond")]
    public Task<MatchDto> Respond(int id, MatchResponseRequest req, CancellationToken ct) => matches.RespondAsync(id, user.UserId, req.Response, ct);
}

/// <summary>FR-12: claims and contact exchange after acceptance.</summary>
[ApiController]
[Route("api/claims")]
[Produces("application/json")]
public sealed class ClaimsController(ClaimService claims, ICurrentUser user) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("write")]
    public async Task<ActionResult<ClaimDto>> Create(CreateClaimRequest req, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await claims.CreateAsync(user.UserId, req, ct));

    /// <summary>Claims the caller submitted and claims received on the caller's reports.</summary>
    [HttpGet]
    public Task<IReadOnlyList<ClaimDto>> Mine(CancellationToken ct) => claims.ForUserAsync(user.UserId, ct);

    [HttpGet("{id:int}")]
    public Task<ClaimDto> Get(int id, CancellationToken ct) => claims.GetAsync(id, user.UserId, ct);

    [HttpPost("{id:int}/accept")]
    public Task<ClaimDto> Accept(int id, ClaimDecisionRequest req, CancellationToken ct) => claims.AcceptAsync(id, user.UserId, req, ct);

    [HttpPost("{id:int}/reject")]
    public Task<ClaimDto> Reject(int id, ClaimDecisionRequest req, CancellationToken ct) => claims.RejectAsync(id, user.UserId, req, ct);

    /// <summary>The reporter takes back an acceptance; contact details stop being shared and another claim can be accepted.</summary>
    [HttpPost("{id:int}/release")]
    public Task<ClaimDto> Release(int id, ClaimDecisionRequest req, CancellationToken ct) => claims.ReleaseAsync(id, user.UserId, req.Note, ct);

    [HttpPost("{id:int}/withdraw")]
    public Task<ClaimDto> Withdraw(int id, CancellationToken ct) => claims.WithdrawAsync(id, user.UserId, ct);

    /// <summary>Contact details of both parties — only for the two parties and only after acceptance.</summary>
    [HttpGet("{id:int}/contact")]
    public Task<ContactExchangeDto> Contact(int id, CancellationToken ct) => claims.GetContactAsync(id, user.UserId, ct);

    [HttpGet("{id:int}/messages")]
    public Task<IReadOnlyList<ClaimMessageDto>> Messages(int id, CancellationToken ct) => claims.MessagesAsync(id, user.UserId, ct);

    /// <summary>Writes to the other person of an accepted claim.</summary>
    [HttpPost("{id:int}/messages")]
    [EnableRateLimiting("write")]
    public async Task<ActionResult<ClaimMessageDto>> SendMessage(int id, SendMessageRequest req, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await claims.SendMessageAsync(id, user.UserId, req.Body, ct));

    /// <summary>A new single-use code for the person who receives the item.</summary>
    [HttpPost("{id:int}/handover-code")]
    [EnableRateLimiting("write")]
    public Task<HandoverCodeDto> HandoverCode(int id, CancellationToken ct) => claims.CreateHandoverCodeAsync(id, user.UserId, ct);

    /// <summary>The person who hands the item over enters the receiver's code; the report closes as returned.</summary>
    [HttpPost("{id:int}/handover")]
    [EnableRateLimiting("write")]
    public Task<ClaimDto> Handover(int id, HandoverRequest req, CancellationToken ct) => claims.ConfirmHandoverAsync(id, user.UserId, req.Code, ct);

    /// <summary>Asks the moderators to look at this claim.</summary>
    [HttpPost("{id:int}/report")]
    [EnableRateLimiting("write")]
    public Task<ClaimDto> Report(int id, ReportClaimRequest req, CancellationToken ct) => claims.ReportAsync(id, user.UserId, req.Reason, ct);
}

[ApiController]
[Route("api/notifications")]
[Produces("application/json")]
public sealed class NotificationsController(NotificationService notifications, ICurrentUser user) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<NotificationDto>> List([FromQuery] bool unreadOnly, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        notifications.ListAsync(user.UserId, unreadOnly, page, pageSize, ct);

    [HttpGet("unread-count")]
    public async Task<object> UnreadCount(CancellationToken ct) => new { count = await notifications.UnreadCountAsync(user.UserId, ct) };

    [HttpPost("{id:long}/read")]
    public async Task<IActionResult> Read(long id, CancellationToken ct)
    {
        await notifications.MarkReadAsync(user.UserId, id, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<object> ReadAll(CancellationToken ct) => new { updated = await notifications.MarkAllReadAsync(user.UserId, ct) };
}

/// <summary>FR-16: flag a report for administrator review.</summary>
[ApiController]
[Route("api/flags")]
public sealed class FlagsController(FlagService flags, ICurrentUser user) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("write")]
    public async Task<IActionResult> Create(CreateFlagRequest req, CancellationToken ct)
    {
        await flags.CreateAsync(user.UserId, req, ct);
        return StatusCode(StatusCodes.Status201Created, new { message = "Thank you. An administrator will review this report." });
    }
}

public sealed record DashboardDto(
    IReadOnlyList<MyReportDto> Reports, IReadOnlyList<MatchDto> Matches, IReadOnlyList<ClaimDto> Claims, int UnreadNotifications);

/// <summary>Personal dashboard: the caller's reports, candidate matches, claims and unread notifications in one call.</summary>
[ApiController]
[Route("api/dashboard")]
[Produces("application/json")]
public sealed class DashboardController(
    ReportService reports, MatchingService matches, ClaimService claims, NotificationService notifications, ICurrentUser user) : ControllerBase
{
    [HttpGet]
    public async Task<DashboardDto> Get(CancellationToken ct) => new(
        await reports.ListMineAsync(user.UserId, null, ct),
        await matches.ForUserAsync(user.UserId, ct),
        await claims.ForUserAsync(user.UserId, ct),
        await notifications.UnreadCountAsync(user.UserId, ct));
}
