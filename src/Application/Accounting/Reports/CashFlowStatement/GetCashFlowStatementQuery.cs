using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Accounting.Reports.Common;

namespace ERP_Government.Application.Accounting.Reports.CashFlowStatement;

[Authorize(Policy = PermissionCodes.ViewCashFlow)]
public class GetCashFlowStatementQuery : IRequest<CashFlowStatementDto>
{
    public string? StartDate { get; init; }

    public string? EndDate { get; init; }

    public int? DisplayLevel { get; init; }
}
