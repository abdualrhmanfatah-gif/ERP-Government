using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Dashboard.GetFinanceDashboard;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Dashboard;

public class Dashboard : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetDashboard)
            .RequireAuthorization(PermissionCodes.DashboardView)
            .Produces<FinanceDashboardResponse>();
    }

    private static async Task<IResult> HandleGetDashboard(
        ISender sender,
        int? fiscalYearId,
        int? fiscalPeriodId,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetFinanceDashboardQuery
            {
                FiscalYearId = fiscalYearId,
                FiscalPeriodId = fiscalPeriodId,
            },
            cancellationToken);

        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }
}
