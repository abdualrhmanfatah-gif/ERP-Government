using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.DTOs;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.FinancialSettings.Queries.ClosingEntries;

// T-017-013 — GetClosingEntryByIdQuery
[Authorize(Policy = PermissionCodes.ClosingEntriesView)]
public class GetClosingEntryByIdQuery : IRequest<Result<ClosingEntryDto>>
{
    public int Id { get; init; }
}

public class GetClosingEntryByIdQueryHandler(
    IApplicationDbContext context,
    IMapper mapper) : IRequestHandler<GetClosingEntryByIdQuery, Result<ClosingEntryDto>>
{
    public async Task<Result<ClosingEntryDto>> Handle(
        GetClosingEntryByIdQuery request,
        CancellationToken cancellationToken)
    {
        var entry = await context.YearEndClosingEntries
            .Include(e => e.FiscalYear)
            .Include(e => e.ReversalOf)
            .FirstOrDefaultAsync(e => e.Id == request.Id, cancellationToken);

        if (entry is null)
            return Result<ClosingEntryDto>.Failure(ErrorCodes.FinancialSettings.ClosingEntryNotFound, ErrorCategory.NotFound, $"Closing entry with ID {request.Id} not found.");

        var dto = mapper.Map<ClosingEntryDto>(entry);

        // مقترح الإقفال يُحسب عند الطلب للسجلات غير المرحلة (M8).
        // بعد الترحيل يمثل القيد المرتبط الحقيقة، وإعادة الحساب من دفتر الأستاذ
        // (الذي صُفّرت فيه الحسابات) يعطي نتائج مضللة — فلا يُحسب.
        if (entry.Status is ClosingEntryStatus.Draft or ClosingEntryStatus.Approved)
        {
            dto.Proposal = await BuildProposalAsync(entry.FiscalYearId, cancellationToken);
        }

        return Result<ClosingEntryDto>.Success(dto);
    }

    private async Task<ClosingProposalDto?> BuildProposalAsync(
        int fiscalYearId,
        CancellationToken cancellationToken)
    {
        var accountNets = await ClosingProposalCalculator.GetAccountNetsAsync(
            context, fiscalYearId, cancellationToken);

        var resultAccountIds = await ClosingProposalCalculator.GetResultAccountIdsAsync(
            context, cancellationToken);

        if (!resultAccountIds.ContainsKey(ClosingProposalCalculator.CurrentSurplusAccountCode))
        {
            return null; // دليل بلا حسابات النتائج — لا مقترح صالح
        }

        return ClosingProposalCalculator.Build(accountNets, resultAccountIds);
    }
}
