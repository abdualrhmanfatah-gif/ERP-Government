using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Accounting.Reports.Common;
using MediatR;

namespace ERP_Government.Application.Reporting.TrialBalance.GetLedgerMovement;

internal class GetLedgerMovementQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetLedgerMovementQuery, LedgerMovementDto>
{
    public async Task<LedgerMovementDto> Handle(
        GetLedgerMovementQuery request,
        CancellationToken cancellationToken)
    {
        return await LedgerMovementReader.ReadAsync(
            dbContext,
            request.AccountId,
            request.FiscalYearId,
            AccountDisplayLevel.Normalize(request.DisplayLevel),
            cancellationToken);
    }
}
