using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Queries.GetCounts;

/// <summary>One count document with its frozen scope and found-state tallies.</summary>
public record CountListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    AssetCountType CountType,
    string ResolvedScopeLabel,
    DateTimeOffset SnapshotAt,
    int TotalLines,
    int FoundCount,
    int NotFoundCount,
    int UnverifiableCount,
    int NotExaminedCount,
    DateTimeOffset? ReviewedAt,
    DateTimeOffset? CompletedAt,
    byte[] RowVersion);

/// <summary>
/// FR-084: the count list. Status and date filters read the operation header; the
/// tallies are computed from the lines, never stored (data-model §3.2).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCountsView)]
public record GetCountsQuery(
    string? Search = null,
    AssetOperationStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<CountListResponse>>;

public class GetCountsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetCountsQuery, PaginatedList<CountListResponse>>
{
    public async Task<PaginatedList<CountListResponse>> Handle(
        GetCountsQuery request, CancellationToken ct)
    {
        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query =
            from count in context.AssetCounts.AsNoTracking()
            join operation in context.AssetOperations.AsNoTracking()
                on count.AssetOperationId equals operation.Id
            where operation.OperationType == AssetOperationType.Count
            select new { count, operation };

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            query = query.Where(x =>
                x.operation.OperationNumber.Contains(search)
                || x.count.ResolvedScopeLabel.Contains(search)
                || (x.operation.Notes != null && x.operation.Notes.Contains(search)));
        }

        if (request.Status is { } status)
            query = query.Where(x => x.operation.Status == status);

        if (request.FromDate is { } fromDate)
            query = query.Where(x => x.operation.OperationDate >= fromDate);

        if (request.ToDate is { } toDate)
            query = query.Where(x => x.operation.OperationDate <= toDate);

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(x => x.operation.OperationDate)
            .ThenByDescending(x => x.operation.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var operationIds = rows.Select(x => x.operation.Id).ToList();

        var tallies = await context.AssetCountLines
            .AsNoTracking()
            .Where(l => operationIds.Contains(l.AssetOperationId))
            .GroupBy(l => new { l.AssetOperationId, l.FoundState })
            .Select(g => new
            {
                g.Key.AssetOperationId,
                g.Key.FoundState,
                Count = g.Count()
            })
            .ToListAsync(ct);

        var items = rows.Select(x =>
        {
            int Tally(AssetCountFoundState state) => tallies
                .Where(t => t.AssetOperationId == x.operation.Id && t.FoundState == state)
                .Sum(t => t.Count);

            var found = Tally(AssetCountFoundState.Found);
            var notFound = Tally(AssetCountFoundState.NotFound);
            var unverifiable = Tally(AssetCountFoundState.Unverifiable);
            var notExamined = Tally(AssetCountFoundState.NotExamined);

            return new CountListResponse(
                x.operation.Id,
                x.operation.OperationNumber,
                x.operation.Status,
                x.operation.OperationDate,
                x.count.CountType,
                x.count.ResolvedScopeLabel,
                x.count.SnapshotAt,
                found + notFound + unverifiable + notExamined,
                found,
                notFound,
                unverifiable,
                notExamined,
                x.count.ReviewedAt,
                x.count.CompletedAt,
                x.operation.RowVersion);
        }).ToList();

        return new PaginatedList<CountListResponse>(items, totalCount, page, pageSize);
    }
}
