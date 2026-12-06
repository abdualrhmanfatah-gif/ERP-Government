using ERP_Government.Application.Assets.JournalLinks.Common;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.JournalLinks.Commands.AllocateExistingEntryLine;

/// <summary>
/// FR-093…FR-096, contracts §11: draws an existing, already posted journal line onto a
/// registration line. The row it writes carries all four allocation fields — and only
/// those — so the same <c>OR</c>-joined constraint that admits a produced link admits
/// this one.
/// </summary>
/// <remarks>
/// <para>
/// The headroom is the frozen base amount of the journal line itself (FR-096): what
/// other allocations already took plus what this one asks for may never pass it
/// (FR-094). The check runs inside the transaction that inserts, and again after the
/// insert, so two attempts racing for the last part of a line cannot both take it —
/// the database offers no isolation level beyond the default here, so the re-read is
/// the guard (reported as a limitation).
/// </para>
/// <para>
/// The operation the row belongs to is the registration line's own operation: an
/// allocation never binds to a caller-chosen operation (FR-093).
/// </para>
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetRegistrationsApprove)]
public record AllocateExistingEntryLineCommand(
    long JournalEntryLineId,
    int AssetRegistrationLineId,
    AssetAllocationRole AllocationRole,
    decimal AllocatedBaseAmount) : IRequest<Result<int>>;

public class AllocateExistingEntryLineCommandHandler(
    IApplicationDbContext context) : IRequestHandler<AllocateExistingEntryLineCommand, Result<int>>
{
    public async Task<Result<int>> Handle(
        AllocateExistingEntryLineCommand request, CancellationToken ct)
    {
        var fields = AllocationRules.Fields(
            request.JournalEntryLineId,
            request.AssetRegistrationLineId,
            request.AllocationRole,
            request.AllocatedBaseAmount);
        if (!fields.Succeeded)
            return fields.To<int>();

        var journalLine = await context.JournalEntryLines
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == request.JournalEntryLineId, ct);
        if (journalLine is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.AllocationFieldsRequired, ErrorCategory.NotFound,
                "سطر القيد المحدد غير موجود",
                nameof(AllocateExistingEntryLineCommand.JournalEntryLineId));

        var registrationLine = await context.AssetRegistrationLines
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == request.AssetRegistrationLineId, ct);
        if (registrationLine is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.AllocationFieldsRequired, ErrorCategory.NotFound,
                "سطر التسجيل المحدد غير موجود",
                nameof(AllocateExistingEntryLineCommand.AssetRegistrationLineId));

        var operation = await context.AssetOperations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == registrationLine.AssetOperationId, ct);
        if (operation is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.AllocationFieldsRequired, ErrorCategory.NotFound,
                "عملية التسجيل المرتبطة بالسطر غير موجودة",
                nameof(AllocateExistingEntryLineCommand.AssetRegistrationLineId));

        // FR-095: a line that is neither debit nor credit can serve no role.
        if ((journalLine.Debit > 0m) == (journalLine.Credit > 0m))
            return Result<int>.Failure(
                ErrorCodes.Assets.AllocationRoleMismatch, ErrorCategory.BusinessRule,
                "سطر القيد لا يحمل مدينًا أو دائنًا");

        var asset = await context.Assets
            .AsNoTracking()
            .Include(a => a.AssetGroup)
            .FirstOrDefaultAsync(a => a.Id == registrationLine.AssetId, ct);

        var roleMatch = AllocationRules.RoleMatch(
            request.AllocationRole,
            journalLine.AccountId,
            journalLine.Debit > 0m,
            asset?.AssetGroup);
        if (!roleMatch.Succeeded)
            return roleMatch.To<int>();

        var journalEntry = await context.JournalEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == journalLine.JournalEntryId, ct);

        var availableBaseAmount = AllocationRules.AvailableBaseAmount(
            journalEntry?.PostingSnapshot, journalLine.Id);

        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var headroom = AllocationRules.Headroom(
            await AllocatedTotalAsync(request.JournalEntryLineId, ct),
            request.AllocatedBaseAmount,
            availableBaseAmount);
        if (!headroom.Succeeded)
            return headroom.To<int>();

        var link = new AssetOperationJournalEntry
        {
            AssetOperationId = registrationLine.AssetOperationId,
            JournalEntryId = journalLine.JournalEntryId,
            LinkPurpose = AssetJournalLinkPurpose.Allocation,
            JournalEntryType = operation.RequiredEffect(),
            JournalEntryLineId = request.JournalEntryLineId,
            AssetRegistrationLineId = request.AssetRegistrationLineId,
            AllocationRole = request.AllocationRole,
            AllocatedBaseAmount = request.AllocatedBaseAmount
        };

        context.AssetOperationJournalEntries.Add(link);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return Result<int>.Failure(
                ErrorCodes.Assets.AllocationFieldsRequired, ErrorCategory.Conflict,
                "تعذّر حفظ ربط التخصيص بسبب إشارة غير صالحة أو تعديل متزامن");
        }

        // FR-094: re-read the total after the insert, inside the same transaction, so a
        // concurrent allocation that committed first is visible here and this one is
        // withdrawn instead of both passing the check.
        var allocatedAfterInsert = await AllocatedTotalAsync(request.JournalEntryLineId, ct);
        if (allocatedAfterInsert > availableBaseAmount)
        {
            context.AssetOperationJournalEntries.Remove(link);
            await context.SaveChangesAsync(CancellationToken.None);
            await transaction.RollbackAsync(CancellationToken.None);

            return Result<int>.Failure(
                ErrorCodes.Assets.AllocationExceedsAvailableAmount, ErrorCategory.BusinessRule,
                "مجموع التخصيصات المتزامنة يتجاوز المبلغ المتاح من سطر القيد");
        }

        await transaction.CommitAsync(ct);

        return Result<int>.Success(link.Id);
    }

    private async Task<decimal> AllocatedTotalAsync(long journalEntryLineId, CancellationToken ct) =>
        await context.AssetOperationJournalEntries
            .Where(l => l.JournalEntryLineId == journalEntryLineId)
            .SumAsync(l => (decimal?)(l.AllocatedBaseAmount ?? 0m), ct) ?? 0m;
}

public class AllocateExistingEntryLineCommandValidator
    : AbstractValidator<AllocateExistingEntryLineCommand>
{
    public AllocateExistingEntryLineCommandValidator()
    {
        RuleFor(x => x.JournalEntryLineId)
            .GreaterThan(0).WithMessage("سطر القيد مطلوب");

        RuleFor(x => x.AssetRegistrationLineId)
            .GreaterThan(0).WithMessage("سطر التسجيل مطلوب");

        RuleFor(x => x.AllocationRole)
            .IsInEnum().WithMessage("دور التخصيص غير صالح");

        RuleFor(x => x.AllocatedBaseAmount)
            .GreaterThan(0m).WithMessage("المبلغ المخصص يجب أن يكون موجبًا");
    }
}
