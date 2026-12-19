using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Accounting.Reports.Common;
using MediatR;

namespace ERP_Government.Application.Reporting.TrialBalance.GetTrialBalanceReport;

[Authorize(Policy = PermissionCodes.ReportingViewTrialBalanceReport)]
public record GetTrialBalanceReportQuery : IRequest<TrialBalanceReportDto>
{
    public int FiscalYearId { get; init; }
    public int? FiscalPeriodId { get; init; }
    public int? DisplayLevel { get; init; }
}
