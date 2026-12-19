using FindBack.Api.Infrastructure;
using FindBack.Application.Claims;
using FindBack.Application.Common;
using FindBack.Application.Matches;
using FindBack.Application.Reports;
using FindBack.Application.Services;
using FindBack.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace FindBack.Api.Controllers;

/// <summary>Lost/found report management, images, per-report matches and claims.</summary>
[ApiController]
[Route("api/reports")]
[Produces("application/json")]
public sealed class ReportsController(
    ReportService reports,
    MatchingService matches,
    ClaimService claims,
    ICurrentUser user) : ControllerBase
{
    [HttpPost("lost")]
    [EnableRateLimiting("write")]
    public async Task<ActionResult<ReportDetailDto>> CreateLost(LostReportInput input, CancellationToken ct)
    {
        var r = await reports.CreateLostAsync(user.UserId, input, ct);
        return CreatedAtAction(nameof(Get), new { type = "lost", id = r.Id }, r);
    }

    [HttpPut("lost/{id:int}")]
    [EnableRateLimiting("write")]
    public Task<ReportDetailDto> UpdateLost(int id, LostReportInput input, CancellationToken ct) => reports.UpdateLostAsync(user.UserId, id, input, ct);

    [HttpPost("found")]
    [EnableRateLimiting("write")]
    public async Task<ActionResult<ReportDetailDto>> CreateFound(FoundReportInput input, CancellationToken ct)
    {
        var r = await reports.CreateFoundAsync(user.UserId, input, ct);
        return CreatedAtAction(nameof(Get), new { type = "found", id = r.Id }, r);
    }

    [HttpPut("found/{id:int}")]
    [EnableRateLimiting("write")]
    public Task<ReportDetailDto> UpdateFound(int id, FoundReportInput input, CancellationToken ct) => reports.UpdateFoundAsync(user.UserId, id, input, ct);

    /// <summary>The caller's own reports with match/claim counts (report history and status management).</summary>
    [HttpGet("mine")]
    public Task<IReadOnlyList<MyReportDto>> Mine([FromQuery] ItemType? type, CancellationToken ct) => reports.ListMineAsync(user.UserId, type, ct);

    [HttpGet("{type}/{id:int}")]
    public Task<ReportDetailDto> Get(string type, int id, CancellationToken ct) =>
        reports.GetAsync(RouteTypes.Parse(type), id, user.UserId, user.IsAdmin, ct);

    [HttpGet("{type}/{id:int}/history")]
    public Task<IReadOnlyList<StatusHistoryDto>> History(string type, int id, CancellationToken ct) =>
        reports.HistoryAsync(RouteTypes.Parse(type), id, user.UserId, user.IsAdmin, ct);

    [HttpPost("{type}/{id:int}/withdraw")]
    public Task<ReportDetailDto> Withdraw(string type, int id, StatusChangeRequest req, CancellationToken ct) =>
        reports.WithdrawAsync(RouteTypes.Parse(type), id, user.UserId, req.Note, ct);

    [HttpPost("{type}/{id:int}/reactivate")]
    public Task<ReportDetailDto> Reactivate(string type, int id, CancellationToken ct) =>
        reports.ReactivateAsync(RouteTypes.Parse(type), id, user.UserId, ct);

    /// <summary>FR-15: mark recovered/returned; closes the report and removes it from search and matching.</summary>
    [HttpPost("{type}/{id:int}/recovered")]
    public Task<ReportDetailDto> Recovered(string type, int id, StatusChangeRequest req, CancellationToken ct) =>
        reports.MarkRecoveredAsync(RouteTypes.Parse(type), id, user.UserId, req.Note, ct);

    [HttpDelete("{type}/{id:int}")]
    public async Task<IActionResult> Delete(string type, int id, CancellationToken ct)
    {
        await reports.DeleteAsync(RouteTypes.Parse(type), id, user.UserId, ct);
        return NoContent();
    }

    /// <summary>Uploads one JPEG or PNG image (≤ 5 MB). Metadata such as GPS tags is stripped.</summary>
    [HttpPost("{type}/{id:int}/images")]
    [EnableRateLimiting("upload")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ImageDto>> UploadImage(string type, int id, IFormFile file, [FromServices] IOptions<ImageOptions> options, CancellationToken ct)
    {
        if (file is null || file.Length == 0) throw AppException.Validation("file", "Choose an image to upload.");
        if (file.Length > options.Value.MaxBytes) throw AppException.Validation("file", $"Images must be {options.Value.MaxBytes / (1024 * 1024)} MB or smaller.");
        using var ms = new MemoryStream((int)file.Length);
        await file.CopyToAsync(ms, ct);
        var image = await reports.AddImageAsync(RouteTypes.Parse(type), id, user.UserId, ms.ToArray(), ct);
        return StatusCode(StatusCodes.Status201Created, image);
    }

    [HttpDelete("{type}/{id:int}/images/{imageId:guid}")]
    public async Task<IActionResult> DeleteImage(string type, int id, Guid imageId, CancellationToken ct)
    {
        await reports.RemoveImageAsync(RouteTypes.Parse(type), id, imageId, user.UserId, ct);
        return NoContent();
    }

    /// <summary>FR-11: candidate matches for one of the caller's reports, best first.</summary>
    [HttpGet("{type}/{id:int}/matches")]
    public Task<IReadOnlyList<MatchDto>> Matches(string type, int id, [FromQuery] bool includeDismissed, CancellationToken ct) =>
        matches.ForReportAsync(RouteTypes.Parse(type), id, user.UserId, includeDismissed, ct);

    /// <summary>Claims received on one of the caller's reports.</summary>
    [HttpGet("{type}/{id:int}/claims")]
    public Task<IReadOnlyList<ClaimDto>> Claims(string type, int id, CancellationToken ct) =>
        claims.ForReportAsync(RouteTypes.Parse(type), id, user.UserId, ct);
}

/// <summary>FR-07/FR-08: keyword search with filters, sorting and pagination over open reports.</summary>
[ApiController]
[Route("api/search")]
[Produces("application/json")]
public sealed class SearchController(SearchService search) : ControllerBase
{
    [HttpGet]
    [EnableRateLimiting("search")]
    public Task<PagedResult<ReportSummaryDto>> Get([FromQuery] SearchQuery query, CancellationToken ct) => search.SearchAsync(query, ct);
}

/// <summary>Serves image binaries after checking that the caller may view the parent report.</summary>
[ApiController]
[Route("api/images")]
public sealed class ImagesController(ReportService reports, ICurrentUser user) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var (stream, contentType) = await reports.OpenImageAsync(id, user.UserId, user.IsAdmin, ct);
        Response.Headers.CacheControl = "private, max-age=300";
        return File(stream, contentType);
    }
}

[ApiController]
[Route("api/categories")]
[Produces("application/json")]
public sealed class CategoriesController(CatalogService catalog) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CategoryDto>> Get(CancellationToken ct) => catalog.CategoriesAsync(false, ct);
}

[ApiController]
[Route("api/places")]
[Produces("application/json")]
public sealed class PlacesController(CatalogService catalog) : ControllerBase
{
    /// <summary>Curated place suggestions (with approximate coordinates) for report forms and filters.</summary>
    [HttpGet]
    public Task<IReadOnlyList<LocationDto>> Get([FromQuery] string? q, CancellationToken ct) => catalog.PlacesAsync(q, ct);
}
