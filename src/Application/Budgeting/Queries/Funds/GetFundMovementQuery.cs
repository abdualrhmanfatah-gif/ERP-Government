using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Reporting.TrialBalance.GetLedgerMovement;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Budgeting.Queries.Funds;

[Authorize(Policy = PermissionCodes.FundsView)]
public record GetFundMovementQuery(int FundId) : IRequest<Result<LedgerMovementDto>>;

public class GetFundMovementQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetFundMovementQuery, Result<LedgerMovementDto>>
{
    public async Task<Result<LedgerMovementDto>> Handle(
        GetFundMovementQuery request,
        CancellationToken cancellationToken)
    {
        var fundAccountId = await context.Funds
            .AsNoTracking()
            .Where(fund => fund.Id == request.FundId)
            .Select(fund => (int?)fund.FundAccountId)
            .FirstOrDefaultAsync(cancellationToken);

        if (fundAccountId is null)
        {
            return Result<LedgerMovementDto>.Failure(
                ErrorCodes.Budgets.FundNotFound,
                ErrorCategory.NotFound,
                $"Fund with ID {request.FundId} not found.");
        }

        var fiscalYearId = await context.FiscalYears
            .AsNoTracking()
            .OrderByDescending(year => year.Status == FiscalYearStatus.Open)
            .ThenByDescending(year => year.IsActive)
            .ThenByDescending(year => year.YearNumber)
            .Select(year => (int?)year.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (fiscalYearId is null)
        {
            return Result<LedgerMovementDto>.Failure(
                ErrorCodes.FinancialSettings.FiscalYearNotFound,
                ErrorCategory.NotFound,
                "No fiscal year is available to show fund movement.");
        }

        var movement = await LedgerMovementReader.ReadAsync(
            context, fundAccountId.Value, fiscalYearId.Value, AccountDisplayLevel.Default, cancellationToken);

        return Result<LedgerMovementDto>.Success(movement);
    }
}
