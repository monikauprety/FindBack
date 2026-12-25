using FindBack.Application.Common;
using FindBack.Domain;
using FindBack.Matching;
using Microsoft.EntityFrameworkCore;

namespace FindBack.Application.Reports;

/// <summary>
/// Keyword search with relevance ordering, filtering and sorting over open lost and found reports (FR-07, FR-08).
/// Query terms are normalised exactly like the stored search columns; a term matches at the start of a word.
/// Relevance = Σ over query terms of (3 if in title) + (1 if anywhere in title/description/characteristics).
/// Closed reports (recovered, withdrawn, removed) are never returned (FR-15).
/// </summary>
public sealed class SearchService(IAppDbContext db)
{
    public const int MaxTerms = 8;
    private const string NeverMatches = "\u0001\u0002";

    private sealed class Row
    {
        public int Type { get; set; }
        public int Id { get; set; }
        public int Score { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateOnly EventDate { get; set; }
    }

    public async Task<PagedResult<ReportSummaryDto>> SearchAsync(SearchQuery query, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var terms = TextNormalizer.Tokenize(query.Q).Distinct().Take(MaxTerms).Select(t => " " + t).ToList();
        var hasTerms = terms.Count > 0;
        while (terms.Count < MaxTerms) terms.Add(NeverMatches);
        string t0 = terms[0], t1 = terms[1], t2 = terms[2], t3 = terms[3], t4 = terms[4], t5 = terms[5], t6 = terms[6], t7 = terms[7];

        var categoryIds = await ResolveCategoryFilterAsync(query.CategoryId, ct);
        var statusIds = query.Status is { } st && ReportStatuses.IsOpen(st)
            ? new[] { (int)st }
            : ReportStatuses.Open.Select(s => (int)s).ToArray();
        var area = string.IsNullOrWhiteSpace(query.Area) ? null : TextNormalizer.Normalize(query.Area);

        IQueryable<Row>? combined = null;

        if (query.Type is null or ItemType.Lost)
        {
            var lost = Filter(db.LostItems.AsNoTracking(), statusIds, categoryIds, query.LocationId, area)
                .Where(r => (query.From == null || r.LostDate >= query.From) && (query.To == null || r.LostDate <= query.To));
            if (hasTerms)
                lost = lost.Where(r => r.SearchText.Contains(t0) || r.SearchText.Contains(t1) || r.SearchText.Contains(t2) || r.SearchText.Contains(t3) ||
                                       r.SearchText.Contains(t4) || r.SearchText.Contains(t5) || r.SearchText.Contains(t6) || r.SearchText.Contains(t7));
            combined = lost.Select(r => new Row
            {
                Type = (int)ItemType.Lost,
                Id = r.Id,
                CreatedAt = r.CreatedAt,
                EventDate = r.LostDate,
                Score = (r.SearchTitle.Contains(t0) ? 3 : 0) + (r.SearchText.Contains(t0) ? 1 : 0) +
                        (r.SearchTitle.Contains(t1) ? 3 : 0) + (r.SearchText.Contains(t1) ? 1 : 0) +
                        (r.SearchTitle.Contains(t2) ? 3 : 0) + (r.SearchText.Contains(t2) ? 1 : 0) +
                        (r.SearchTitle.Contains(t3) ? 3 : 0) + (r.SearchText.Contains(t3) ? 1 : 0) +
                        (r.SearchTitle.Contains(t4) ? 3 : 0) + (r.SearchText.Contains(t4) ? 1 : 0) +
                        (r.SearchTitle.Contains(t5) ? 3 : 0) + (r.SearchText.Contains(t5) ? 1 : 0) +
                        (r.SearchTitle.Contains(t6) ? 3 : 0) + (r.SearchText.Contains(t6) ? 1 : 0) +
                        (r.SearchTitle.Contains(t7) ? 3 : 0) + (r.SearchText.Contains(t7) ? 1 : 0)
            });
        }

        if (query.Type is null or ItemType.Found)
        {
            var found = Filter(db.FoundItems.AsNoTracking(), statusIds, categoryIds, query.LocationId, area)
                .Where(r => (query.From == null || r.FoundDate >= query.From) && (query.To == null || r.FoundDate <= query.To));
            if (hasTerms)
                found = found.Where(r => r.SearchText.Contains(t0) || r.SearchText.Contains(t1) || r.SearchText.Contains(t2) || r.SearchText.Contains(t3) ||
                                         r.SearchText.Contains(t4) || r.SearchText.Contains(t5) || r.SearchText.Contains(t6) || r.SearchText.Contains(t7));
            var foundRows = found.Select(r => new Row
            {
                Type = (int)ItemType.Found,
                Id = r.Id,
                CreatedAt = r.CreatedAt,
                EventDate = r.FoundDate,
                Score = (r.SearchTitle.Contains(t0) ? 3 : 0) + (r.SearchText.Contains(t0) ? 1 : 0) +
                        (r.SearchTitle.Contains(t1) ? 3 : 0) + (r.SearchText.Contains(t1) ? 1 : 0) +
                        (r.SearchTitle.Contains(t2) ? 3 : 0) + (r.SearchText.Contains(t2) ? 1 : 0) +
                        (r.SearchTitle.Contains(t3) ? 3 : 0) + (r.SearchText.Contains(t3) ? 1 : 0) +
                        (r.SearchTitle.Contains(t4) ? 3 : 0) + (r.SearchText.Contains(t4) ? 1 : 0) +
                        (r.SearchTitle.Contains(t5) ? 3 : 0) + (r.SearchText.Contains(t5) ? 1 : 0) +
                        (r.SearchTitle.Contains(t6) ? 3 : 0) + (r.SearchText.Contains(t6) ? 1 : 0) +
                        (r.SearchTitle.Contains(t7) ? 3 : 0) + (r.SearchText.Contains(t7) ? 1 : 0)
            });
            combined = combined is null ? foundRows : combined.Concat(foundRows);
        }

        var total = await combined!.CountAsync(ct);
        var sort = query.Sort == SearchSort.Relevance && !hasTerms ? SearchSort.Newest : query.Sort;
        var ordered = sort switch
        {
            SearchSort.Relevance => combined!.OrderByDescending(r => r.Score).ThenByDescending(r => r.CreatedAt),
            SearchSort.Oldest => combined!.OrderBy(r => r.CreatedAt),
            SearchSort.EventDateDesc => combined!.OrderByDescending(r => r.EventDate).ThenByDescending(r => r.CreatedAt),
            _ => combined!.OrderByDescending(r => r.CreatedAt)
        };
        var pageRows = await ordered.ThenBy(r => r.Type).ThenBy(r => r.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        var summaries = await LoadSummariesAsync(pageRows.Select(r => ((ItemType)r.Type, r.Id)).ToList(), ct);
        var maxScore = hasTerms ? Math.Max(1, terms.Count(t => t != NeverMatches) * 4) : 1;
        var items = pageRows
            .Where(r => summaries.ContainsKey(((ItemType)r.Type, r.Id)))
            .Select(r => summaries[((ItemType)r.Type, r.Id)] with { Relevance = hasTerms ? Math.Round((double)r.Score / maxScore, 3) : null })
            .ToList();
        return new PagedResult<ReportSummaryDto>(items, page, pageSize, total);
    }

    private static IQueryable<T> Filter<T>(IQueryable<T> q, int[] statusIds, int[]? categoryIds, int? locationId, string? area) where T : ItemReport
    {
        q = q.Where(r => !r.IsDeleted && !r.HiddenPendingReview && statusIds.Contains(r.StatusId));
        if (categoryIds is not null) q = q.Where(r => categoryIds.Contains(r.CategoryId));
        if (locationId is not null) q = q.Where(r => r.LocationId == locationId);
        if (area is not null) q = q.Where(r => r.Location != null && (r.Location.NormalizedArea == area || r.Location.NormalizedName == area));
        return q;
    }

    /// <summary>A parent category filter includes its sub-categories.</summary>
    private async Task<int[]?> ResolveCategoryFilterAsync(int? categoryId, CancellationToken ct)
    {
        if (categoryId is null) return null;
        var ids = await db.Categories.Where(c => c.Id == categoryId || c.ParentId == categoryId).Select(c => c.Id).ToListAsync(ct);
        return ids.Count == 0 ? [categoryId.Value] : ids.ToArray();
    }

    /// <summary>Loads public-safe summaries for a set of reports.</summary>
    public async Task<Dictionary<(ItemType, int), ReportSummaryDto>> LoadSummariesAsync(IReadOnlyCollection<(ItemType Type, int Id)> keys, CancellationToken ct)
    {
        var result = new Dictionary<(ItemType, int), ReportSummaryDto>();
        var lostIds = keys.Where(k => k.Type == ItemType.Lost).Select(k => k.Id).ToList();
        var foundIds = keys.Where(k => k.Type == ItemType.Found).Select(k => k.Id).ToList();

        if (lostIds.Count > 0)
        {
            var rows = await db.LostItems.AsNoTracking().Where(r => lostIds.Contains(r.Id) && !r.HiddenPendingReview)
                .Select(r => new
                {
                    r.Id, r.Title, Cat = r.Category!.Name, r.CategoryId, Place = r.Location != null ? r.Location.Name : null,
                    Area = r.Location != null ? r.Location.AreaOrCity : null, Date = r.LostDate, r.StatusId, r.CreatedAt,
                    Thumb = db.ItemImages.Where(i => i.LostItemId == r.Id && !i.IsRemoved && r.CategoryId != CategoryRules.DocumentsGroup && r.Category!.ParentId != CategoryRules.DocumentsGroup).OrderBy(i => i.UploadedAt).Select(i => (Guid?)i.Id).FirstOrDefault()
                }).ToListAsync(ct);
            foreach (var r in rows)
                result[(ItemType.Lost, r.Id)] = new ReportSummaryDto(ItemType.Lost, r.Id, r.Title, r.Cat, r.CategoryId, r.Place, r.Area, r.Date,
                    (ReportStatusCode)r.StatusId, r.Thumb is { } t ? ReportService.ImageUrl(t) : null, r.CreatedAt, null);
        }

        if (foundIds.Count > 0)
        {
            var rows = await db.FoundItems.AsNoTracking().Where(r => foundIds.Contains(r.Id) && !r.HiddenPendingReview)
                .Select(r => new
                {
                    r.Id, r.Title, Cat = r.Category!.Name, r.CategoryId, Place = r.Location != null ? r.Location.Name : null,
                    Area = r.Location != null ? r.Location.AreaOrCity : null, Date = r.FoundDate, r.StatusId, r.CreatedAt,
                    Thumb = db.ItemImages.Where(i => i.FoundItemId == r.Id && !i.IsRemoved && r.CategoryId != CategoryRules.DocumentsGroup && r.Category!.ParentId != CategoryRules.DocumentsGroup).OrderBy(i => i.UploadedAt).Select(i => (Guid?)i.Id).FirstOrDefault()
                }).ToListAsync(ct);
            foreach (var r in rows)
                result[(ItemType.Found, r.Id)] = new ReportSummaryDto(ItemType.Found, r.Id, r.Title, r.Cat, r.CategoryId, r.Place, r.Area, r.Date,
                    (ReportStatusCode)r.StatusId, r.Thumb is { } t ? ReportService.ImageUrl(t) : null, r.CreatedAt, null);
        }

        return result;
    }
}
