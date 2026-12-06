using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Receipts.Queries.GetReceipts;

[Authorize(Policy = PermissionCodes.AssetReceiptsView)]
public record GetReceiptsQuery(
    string? Search = null,
    string? Status = null,
    string? SourceType = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<AssetReceiptListResponse>>;

public class GetReceiptsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetReceiptsQuery, PaginatedList<AssetReceiptListResponse>>
{
    public async Task<PaginatedList<AssetReceiptListResponse>> Handle(
        GetReceiptsQuery request,
        CancellationToken cancellationToken)
    {
        IQueryable<AssetReceipt> query = context.AssetReceipts
            .Include(r => r.Location)
            .Include(r => r.ReceivedByEmployee);

        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<AssetOperationStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(r =>
                context.AssetOperations.Any(o => o.Id == r.AssetOperationId && o.Status == status));
        }

        if (!string.IsNullOrWhiteSpace(request.SourceType)
            && Enum.TryParse<AssetReceiptSource>(request.SourceType, ignoreCase: true, out var sourceType))
        {
            query = query.Where(r => r.SourceType == sourceType);
        }

        if (request.FromDate.HasValue)
            query = query.Where(r =>
                context.AssetOperations.Any(o => o.Id == r.AssetOperationId && o.OperationDate >= request.FromDate.Value));

        if (request.ToDate.HasValue)
            query = query.Where(r =>
                context.AssetOperations.Any(o => o.Id == r.AssetOperationId && o.OperationDate <= request.ToDate.Value));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(r =>
                r.HandoverReference != null && r.HandoverReference.ToLower().Contains(search) ||
                context.AssetOperations.Any(o => o.Id == r.AssetOperationId && o.OperationNumber.ToLower().Contains(search)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var receipts = await query
            .OrderByDescending(r => r.AssetOperationId)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        if (receipts.Count == 0)
        {
            return new PaginatedList<AssetReceiptListResponse>(
                [], totalCount, request.Page, request.PageSize);
        }

        // The header's key is the operation id, so one round trip brings back both
        // the document header and its lifecycle.
        var operationIds = receipts.Select(r => r.AssetOperationId).ToList();
        var operations = await context.AssetOperations
            .Where(o => operationIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);

        var lines = await context.AssetReceiptLines
            .Where(l => operationIds.Contains(l.AssetOperationId))
            .ToListAsync(cancellationToken);

        var linesByOperation = lines
            .GroupBy(l => l.AssetOperationId)
            .ToDictionary(g => g.Key, g => (IReadOnlyCollection<AssetReceiptLine>)g.ToList());

        var items = receipts
            .Where(r => operations.ContainsKey(r.AssetOperationId))
            .Select(r =>
            {
                var operation = operations[r.AssetOperationId];
                return r.ToListResponse(
                    operation.OperationNumber,
                    operation.OperationType,
                    operation.Status,
                    operation.OperationDate,
                    r.Location?.Name,
                    r.ReceivedByEmployee?.Name,
                    linesByOperation.TryGetValue(r.AssetOperationId, out var receiptLines)
                        ? receiptLines
                        : []);
            })
            .ToList();

        return new PaginatedList<AssetReceiptListResponse>(
            items, totalCount, request.Page, request.PageSize);
    }
}
