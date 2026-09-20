using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Application.Common.Security;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationRuns;

[Authorize(Policy = PermissionCodes.AssetDepreciationView)]
public record GetDepreciationRunsQuery(
    int? FiscalYearId = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<DepreciationRunResponse>>;

public record DepreciationRunResponse(
    int Id,
    string RunNumber,
    string FiscalYear,
    int PeriodNumber,
    DateOnly DepreciationDate,
    int AssetsCount,
    decimal TotalDepreciation,
    string Status,
    int? JournalEntryId,
    string? MissedPeriodsPolicy);

public class GetDepreciationRunsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetDepreciationRunsQuery, PaginatedList<DepreciationRunResponse>>
{
    public async Task<PaginatedList<DepreciationRunResponse>> Handle(GetDepreciationRunsQuery request, CancellationToken ct)
    {
        IQueryable<AssetDepreciationRun> query = context.AssetDepreciationRuns
            .Include(r => r.FiscalYear)
            .Include(r => r.FiscalPeriod);
        if (request.FiscalYearId.HasValue)
            query = query.Where(r => r.FiscalYearId == request.FiscalYearId.Value);
        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<AssetDepreciationRunStatus>(request.Status, true, out var status))
            query = query.Where(r => r.Status == status);

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(r => r.DepreciationDate)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(ct);

        var runIds = items.Select(r => r.Id).ToList();
        var totals = await context.DepreciationScheduleLines
            .Where(s => runIds.Contains(s.DepreciationRunId))
            .GroupBy(s => s.DepreciationRunId)
            .Select(g => new { RunId = g.Key, Total = g.Sum(s => s.Amount), Count = g.Count() })
            .ToDictionaryAsync(x => x.RunId, x => (x.Total, x.Count), ct);

        var responses = items.Select(r =>
        {
            var (total, count) = totals.GetValueOrDefault(r.Id);
            return new DepreciationRunResponse(
                r.Id,
                r.RunNumber,
                r.FiscalYear!.Name,
                r.FiscalPeriod!.PeriodNumber,
                r.DepreciationDate,
                count,
                total,
                r.Status.ToString(),
                r.JournalEntryId,
                r.MissedPeriodsPolicy);
        }).ToList();

        return new PaginatedList<DepreciationRunResponse>(responses, totalCount, request.Page, request.PageSize);
    }
}
