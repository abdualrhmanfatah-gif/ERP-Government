using ERP_Government.Application.Accounting.Integration.Assets;
using ERP_Government.Application.Assets.Common;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Commands.ReverseOperation;

/// <summary>
/// FR-022a, FR-101, FR-102: one complete, non-repeatable reversal per original — a new
/// operation pointing back at the original, never an edit of it.
/// </summary>
/// <remarks>
/// <para>
/// The reversal is dated on its own <see cref="ReverseOperationCommand.EffectiveDate"/>,
/// bound to the open fiscal period that covers that date — never to the original's
/// date or period (R13): a March operation reversed in May lands in May, and the
/// closed period of March does not refuse a correction made in an open May.
/// </para>
/// <para>
/// A financial reversal stays <c>Approved</c> and asks for its negating entry through
/// the same posting gateway as every other asset effect, carrying
/// <c>SourceOperation = Reverse</c>; only once that entry is confirmed does the
/// original become <c>Reversed</c> (FR-014a, research D21). A non-financial type has
/// nothing to confirm, so the reversal completes here and the original is displaced in
/// the same save — with a transfer's custody restored from its lines (R16).
/// </para>
/// <para>
/// The reversal document, its posting request, and the displacement all commit inside
/// one transaction, so a failure between them leaves nothing behind for redelivery to
/// not recover (R15). No line rows are copied: the reversal derives from the original
/// and from the entry it already posted (research, data-model §15).
/// </para>
/// </remarks>
[Authorize]
public record ReverseOperationCommand(
    int AssetOperationId,
    byte[] RowVersion,
    DateOnly EffectiveDate,
    string Reason) : IRequest<Result<int>>;

public class ReverseOperationCommandHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user,
    IDocumentSequenceService sequenceService) : IRequestHandler<ReverseOperationCommand, Result<int>>
{
    public async Task<Result<int>> Handle(ReverseOperationCommand request, CancellationToken ct)
    {
        var original = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (original is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "أمر الأصل غير موجود", nameof(ReverseOperationCommand.AssetOperationId));

        var authorized = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, original, AssetOperationAction.Reverse);
        if (!authorized.Succeeded)
            return Result<int>.Failure(
                authorized.Code ?? ErrorCodes.Request.Forbidden,
                authorized.Category ?? ErrorCategory.Authorization,
                authorized.Message ?? "ليس لديك صلاحية لعكس هذا النوع من العمليات",
                authorized.Target);

        var concurrency = AssetOperationConcurrency.Check(original.RowVersion, request.RowVersion);
        if (concurrency is not null)
            return Result<int>.Failure(
                concurrency.Code ?? ErrorCodes.Request.ConcurrencyConflict,
                concurrency.Category ?? ErrorCategory.Conflict,
                concurrency.Message ?? "تم تعديل أمر الأصل من قبل مستخدم آخر",
                concurrency.Target);

        // FR-022a: a reversal never points anywhere itself — the document that already
        // reverses an original cannot be reversed again.
        if (original.ReversalOfOperationId is not null)
            return Result<int>.Failure(
                ErrorCodes.Assets.CannotReverseReversal, ErrorCategory.BusinessRule,
                "لا يمكن عكس عملية عكس",
                nameof(ReverseOperationCommand.AssetOperationId));

        // One reversal per original — the same rule the filtered unique index enforces,
        // checked here so the refusal arrives as a code instead of a constraint error.
        if (await context.AssetOperations.AnyAsync(
                o => o.ReversalOfOperationId == original.Id, ct))
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationAlreadyReversed, ErrorCategory.Conflict,
                "عُكس هذا الأمر من قبل؛ العكس الواحد لكل عملية أصلية",
                nameof(ReverseOperationCommand.AssetOperationId));

        if (original.Status != AssetOperationStatus.Completed)
            return Result<int>.Failure(
                ErrorCodes.Assets.ReversalNotAllowed, ErrorCategory.BusinessRule,
                "لا يُعكس إلا أمر منفَّذ ومكتمل",
                nameof(ReverseOperationCommand.AssetOperationId));

        // FR-101 (R13): the reversal's period is the one covering its own effective
        // date, and that period must be open — the original's period binding does not
        // decide, and a locked March does not refuse an open-May correction.
        var period = await AssetPostingGuards.ResolveOpenPeriodAsync(
            context, request.EffectiveDate, ct);
        if (!period.Succeeded)
            return Result<int>.Failure(
                period.Code ?? ErrorCodes.Request.ValidationFailed,
                period.Category ?? ErrorCategory.Validation,
                period.Message ?? "تعذّر تحديد فترة تاريخ العكس",
                nameof(ReverseOperationCommand.EffectiveDate));

        // FR-102: no later live effect on the same asset may be silently contradicted
        // — the guard is anchored to the original's date, whatever day the reversal
        // itself carries.
        if (await OperationPeriodGuard.EnsureNoConflictingLaterOperationAsync(context, original, ct) is { } conflict)
            return Result<int>.Failure(
                conflict.Code ?? ErrorCodes.Assets.ReversalNotAllowed,
                conflict.Category ?? ErrorCategory.BusinessRule,
                conflict.Message ?? "توجد عملية لاحقة تتعارض مع هذا العكس",
                conflict.Target);

        IReadOnlyList<AssetOperationEntryLine>? reversingLines = null;
        if (original.HasLedgerEffect())
        {
            var derived = await ReversalPostingLines.DeriveAsync(context, original, ct);
            if (!derived.Succeeded)
                return Result<int>.Failure(
                    derived.Code ?? ErrorCodes.Request.InternalError,
                    derived.Category ?? ErrorCategory.BusinessRule,
                    derived.Message ?? "تعذّر اشتقاق أسطر قيد العكس",
                    derived.Target);

            reversingLines = derived.Value;
        }

        var transferLines = original.OperationType == AssetOperationType.Transfer
            ? await context.AssetTransferLines
                .Where(l => l.AssetOperationId == original.Id)
                .Include(l => l.Asset)
                .OrderBy(l => l.LineNumber)
                .ToListAsync(ct)
            : null;

        var now = DateTimeOffset.UtcNow;
        var reversal = new AssetOperation
        {
            OperationNumber = await sequenceService.GenerateNextNumberAsync(
                ReceiptSourceTypes.AssetOperationDocumentType, ct),
            OperationType = original.OperationType,
            OperationDate = request.EffectiveDate,
            Status = original.HasLedgerEffect()
                ? AssetOperationStatus.Approved
                : AssetOperationStatus.Completed,
            FiscalPeriodId = period.Value!.Id,
            ReversalOfOperationId = original.Id,
            Reason = request.Reason,
            Notes = original.Notes,
            ApprovedById = user.Id,
            ApprovedAt = now,
            ExecutedById = user.Id,
            ExecutedAt = now
        };

        context.AssetOperations.Add(reversal);

        var ownsTransaction = context.Database.CurrentTransaction is null;
        var transaction = context.Database.CurrentTransaction
            ?? await context.Database.BeginTransactionAsync(ct);

        try
        {
            await context.SaveChangesAsync(ct);

            if (reversingLines is not null)
            {
                // Raised while the reversal is Approved; the confirmation handler
                // completes it and only then displaces the original (FR-014a, D21).
                reversal.RequestPostingAttempt(
                    reversingLines,
                    $"عكس {original.OperationNumber}: {request.Reason}");
                await context.SaveChangesAsync(ct);
            }
            else
            {
                // R16: a transfer reversal restores the custody the execution moved,
                // re-verified against the card's current state, in the same commit as
                // the displacement (FR-022a).
                if (transferLines is not null)
                {
                    foreach (var line in transferLines)
                    {
                        if (line.Asset is null)
                            return Result<int>.Failure(
                                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                                $"الأصل في سطر النقل {line.LineNumber} غير موجود.",
                                nameof(ReverseOperationCommand.AssetOperationId));

                        if (line.Asset.LocationId != line.ToLocationId
                            || line.Asset.EmployeeId != line.ToEmployeeId
                            || line.Asset.DepartmentId != line.ToDepartmentId)
                            return Result<int>.Failure(
                                ErrorCodes.Assets.TransferSourceStateMismatch, ErrorCategory.BusinessRule,
                                $"حالة الأصل في سطر النقل {line.LineNumber} تغيرت بعد التنفيذ؛ لا يُعكس الحالي.",
                                nameof(ReverseOperationCommand.AssetOperationId));

                        line.Asset.LocationId = line.FromLocationId;
                        line.Asset.EmployeeId = line.FromEmployeeId;
                        line.Asset.DepartmentId = line.FromDepartmentId;
                    }
                }

                // Nothing to confirm: the reversal and the displacement settle together.
                original.Status = AssetOperationStatus.Reversed;
                try
                {
                    await context.SaveChangesAsync(ct);
                }
                catch (DbUpdateConcurrencyException)
                {
                    return Result<int>.Failure(
                        ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                        "تم تعديل أمر الأصل من قبل مستخدم آخر؛ أعد التحميل ثم أعد المحاولة");
                }
            }

            if (ownsTransaction)
                await transaction.CommitAsync(ct);

            return Result<int>.Success(reversal.Id);
        }
        catch (DbUpdateException)
        {
            if (ownsTransaction)
                await transaction.RollbackAsync(CancellationToken.None);

            // The filtered unique index lost the race: another reversal of the same
            // original committed first (FR-022a).
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationAlreadyReversed, ErrorCategory.Conflict,
                "عُكس هذا الأمر من قبل؛ العكس الواحد لكل عملية أصلية",
                nameof(ReverseOperationCommand.AssetOperationId));
        }
        catch
        {
            if (ownsTransaction)
                await transaction.RollbackAsync(CancellationToken.None);

            throw;
        }
        finally
        {
            if (ownsTransaction)
                await transaction.DisposeAsync();
        }
    }
}

public class ReverseOperationCommandValidator : AbstractValidator<ReverseOperationCommand>
{
    public ReverseOperationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الأصل مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");

        RuleFor(x => x.EffectiveDate)
            .NotEmpty().WithMessage("تاريخ سريان العكس مطلوب");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("سبب العكس مطلوب")
            .MaximumLength(1000).WithMessage("سبب العكس لا يتجاوز 1000 حرف");
    }
}
