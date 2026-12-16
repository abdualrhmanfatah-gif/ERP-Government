using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Inventory.Entities;

namespace ERP_Government.Application.Inventory.StockTransactions.Queries.GetStockTransactions;

[Authorize(Policy = PermissionCodes.StockTransactionsView)]
public record GetStockTransactionsQuery(
    string? Search = null,
    int? ItemId = null,
    int? WarehouseId = null,
    int? LocationId = null,
    string? TransactionType = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<StockTransaction>>;

public class GetStockTransactionsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetStockTransactionsQuery, PaginatedList<StockTransaction>>
{
    public async Task<PaginatedList<StockTransaction>> Handle(
        GetStockTransactionsQuery request,
        CancellationToken cancellationToken)
    {
        IQueryable<StockTransaction> query = context.StockTransactions
            .Include(t => t.Item)
            .Include(t => t.Warehouse)
            .Include(t => t.Location)
            .Include(t => t.Unit);

        if (request.ItemId.HasValue)
            query = query.Where(t => t.ItemId == request.ItemId.Value);

        if (request.WarehouseId.HasValue)
            query = query.Where(t => t.WarehouseId == request.WarehouseId.Value);

        if (request.LocationId.HasValue)
            query = query.Where(t => t.LocationId == request.LocationId.Value);

        if (!string.IsNullOrWhiteSpace(request.TransactionType))
            query = query.Where(t => t.TransactionType == request.TransactionType.Trim());

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(t =>
                t.TransactionNumber.ToLower().Contains(search) ||
                (t.ReferenceNumber != null && t.ReferenceNumber.ToLower().Contains(search)) ||
                (t.Item != null && t.Item.Code.ToLower().Contains(search)) ||
                (t.Item != null && t.Item.Name.ToLower().Contains(search)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.TransactionDate)
            .ThenByDescending(t => t.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        return new PaginatedList<StockTransaction>(items, totalCount, request.Page, request.PageSize);
    }
}