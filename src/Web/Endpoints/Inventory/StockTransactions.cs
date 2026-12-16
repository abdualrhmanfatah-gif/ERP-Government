using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Inventory.StockTransactions.Queries.GetStockTransactions;
using ERP_Government.Domain.Inventory.Entities;

namespace ERP_Government.Web.Endpoints.Inventory;

public class StockTransactions : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.StockTransactionsView)
            .Produces<PaginatedList<StockTransaction>>();
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        int? itemId = null,
        int? warehouseId = null,
        int? locationId = null,
        string? transactionType = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetStockTransactionsQuery(
            search, itemId, warehouseId, locationId, transactionType, page, pageSize));
        return Results.Ok(result);
    }
}