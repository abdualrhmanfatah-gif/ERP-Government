using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Transfers.Queries.GetTransfers;

/// <summary>
/// The transfer documents list (contracts §12): paged, filterable by status,
/// date range, and operation number, permission-gated by
/// <c>AssetTransfers.View</c>. The response carries no amount or currency
/// (FR-055).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetTransfersView)]
public record GetTransfersQuery(
    string? Search = null,
    string? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<TransferListResponse>>;

public record TransferListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int LineCount,
    string? Reason);

public class GetTransfersQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetTransfersQuery, PaginatedList<TransferListResponse>>
{
    public async Task<PaginatedList<TransferListResponse>> Handle(
        GetTransfersQuery request, CancellationToken cancellationToken)
    {
        IQueryable<AssetTransfer> query = context.AssetTransfers;

        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<AssetOperationStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId && o.Status == status));
        }

        if (request.FromDate.HasValue)
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId
                    && o.OperationDate >= request.FromDate.Value));

        if (request.ToDate.HasValue)
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId
                    && o.OperationDate <= request.ToDate.Value));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId
                    && o.OperationNumber.ToLower().Contains(search)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var headers = await query
            .OrderByDescending(h => h.AssetOperationId)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        if (headers.Count == 0)
            return new PaginatedList<TransferListResponse>([], totalCount, request.Page, request.PageSize);

        var operationIds = headers.Select(h => h.AssetOperationId).ToList();
        var operations = await context.AssetOperations
            .Where(o => operationIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);
        var lineCounts = await context.AssetTransferLines
            .Where(l => operationIds.Contains(l.AssetOperationId))
            .GroupBy(l => l.AssetOperationId)
            .Select(g => new { g.Key, LineCount = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.LineCount, cancellationToken);

        var items = headers
            .Where(h => operations.ContainsKey(h.AssetOperationId))
            .Select(h =>
            {
                var operation = operations[h.AssetOperationId];
                lineCounts.TryGetValue(h.AssetOperationId, out var lineCount);
                return new TransferListResponse(
                    h.AssetOperationId,
                    operation.OperationNumber,
                    operation.Status,
                    operation.OperationDate,
                    lineCount,
                    operation.Reason);
            })
            .ToList();

        return new PaginatedList<TransferListResponse>(
            items, totalCount, request.Page, request.PageSize);
    }
}
