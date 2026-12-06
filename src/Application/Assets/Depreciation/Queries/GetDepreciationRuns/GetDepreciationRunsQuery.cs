using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationRuns;

/// <summary>
/// The depreciation runs list (contracts §3.8): paged, filterable by status, fiscal
/// period, date range, and operation number, permission-gated by
/// <c>AssetDepreciation.View</c> (FR-077).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDepreciationView)]
public record GetDepreciationRunsQuery(
    string? Search = null,
    AssetOperationStatus? Status = null,
    int? FiscalPeriodId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<DepreciationRunListResponse>>;

public record DepreciationRunListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int? FiscalPeriodId,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy,
    int ProcessedAssetCount,
    int LineCount,
    decimal TotalAmount,
    byte[] RowVersion);

public class GetDepreciationRunsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetDepreciationRunsQuery, PaginatedList<DepreciationRunListResponse>>
{
    public async Task<PaginatedList<DepreciationRunListResponse>> Handle(
        GetDepreciationRunsQuery request, CancellationToken cancellationToken)
    {
        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query =
            from header in context.AssetDepreciationRuns
            join operation in context.AssetOperations
                on header.AssetOperationId equals operation.Id
            where operation.OperationType == AssetOperationType.Depreciation
            select new { header, operation };

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(x => x.operation.OperationNumber.ToLower().Contains(search));
        }

        if (request.Status is { } status)
            query = query.Where(x => x.operation.Status == status);

        if (request.FiscalPeriodId is { } fiscalPeriodId)
            query = query.Where(x => x.operation.FiscalPeriodId == fiscalPeriodId);

        if (request.FromDate is { } fromDate)
            query = query.Where(x => x.operation.OperationDate >= fromDate);

        if (request.ToDate is { } toDate)
            query = query.Where(x => x.operation.OperationDate <= toDate);

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(x => x.operation.OperationDate)
            .ThenByDescending(x => x.operation.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        // The aggregates are computed per page so the list never loads the run's
        // lines into memory (FR-116) and the database keeps the arithmetic.
        var items = new List<DepreciationRunListResponse>(rows.Count);
        foreach (var row in rows)
        {
            var lines = context.AssetDepreciationLines
                .Where(l => l.AssetOperationId == row.operation.Id);

            var processedAssetCount = await lines
                .Select(l => l.AssetId)
                .Distinct()
                .CountAsync(cancellationToken);
            var lineCount = await lines.CountAsync(cancellationToken);
            var totalAmount = await lines.SumAsync(l => l.Amount, cancellationToken);

            items.Add(new DepreciationRunListResponse(
                row.operation.Id,
                row.operation.OperationNumber,
                row.operation.Status,
                row.operation.OperationDate,
                row.operation.FiscalPeriodId,
                row.header.PeriodFrom,
                row.header.PeriodTo,
                row.header.MissedPeriodsPolicy,
                processedAssetCount,
                lineCount,
                totalAmount,
                row.operation.RowVersion));
        }

        return new PaginatedList<DepreciationRunListResponse>(items, totalCount, page, pageSize);
    }
}
