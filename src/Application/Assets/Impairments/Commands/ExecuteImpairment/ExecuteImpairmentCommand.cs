using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Impairments.Commands.ExecuteImpairment;

/// <summary>
/// FR-071…FR-075, contracts §8: the approved → posting edge of an impairment.
/// The reason, the positive amount, the non-negative carrying amount, the
/// per-line recovery ceiling derived from the asset's history, and the
/// snapshot's own arithmetic are re-verified from the stored rows and the live
/// projection; the legs are derived from those same rows — recognising credits
/// the accumulated impairment and recovering debits it, each balanced on the
/// asset's group disposal account — and the status waits for the ledger
/// confirmation (FR-014a). A recovery is an ordinary event here: it never
/// rewrites, reverses, or cancels the loss it recovers from (FR-072).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetImpairmentsExecute)]
public record ExecuteImpairmentCommand(int AssetOperationId) : IRequest<Result>;

public class ExecuteImpairmentCommandHandler(
    IApplicationDbContext context,
    IAssetValuationService valuations,
    IUser user) : IRequestHandler<ExecuteImpairmentCommand, Result>
{
    public async Task<Result> Handle(ExecuteImpairmentCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Impairment)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية انخفاض القيمة غير موجودة.",
                nameof(ExecuteImpairmentCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Cancelled)
            return Result.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "عملية انخفاض القيمة ملغاة ولا يمكن تنفيذها.",
                nameof(ExecuteImpairmentCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.Conflict,
                "نُفّذت عملية انخفاض القيمة مسبقًا.",
                nameof(ExecuteImpairmentCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يُنفَّذ ما لم يكن معتمدًا.",
                nameof(ExecuteImpairmentCommand.AssetOperationId));

        // FR-102 (R13): a backdated execution must not silently contradict a live
        // later effect on the same asset — the later correction is handled first.
        if (await OperationPeriodGuard.EnsureNoConflictingLaterOperationAsync(
                context, operation, ct) is { } impairConflict)
            return impairConflict;

        var header = await context.AssetImpairments
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "رأس انخفاض القيمة غير موجود لهذه العملية.",
                nameof(ExecuteImpairmentCommand.AssetOperationId));

        var lines = await context.AssetImpairmentLines
            .Where(l => l.AssetOperationId == operation.Id)
            .Include(l => l.Asset)
            .OrderBy(l => l.LineNumber)
            .ToListAsync(ct);
        if (lines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ انخفاض القيمة دون أسطر.",
                nameof(ExecuteImpairmentCommand.AssetOperationId));

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line.Reason))
                return Result.Failure(
                    ErrorCodes.Assets.ImpairmentReasonRequired, ErrorCategory.Validation,
                    $"سبب الانخفاض إلزامي في السطر {line.LineNumber}.",
                    nameof(ExecuteImpairmentCommand.AssetOperationId));

            if (line.Amount <= 0m)
                return Result.Failure(
                    ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                    $"يجب أن يكون مبلغ السطر {line.LineNumber} قيمة موجبة.",
                    nameof(ExecuteImpairmentCommand.AssetOperationId));

            if (line.CarryingAmountAfter < 0m)
                return Result.Failure(
                    ErrorCodes.Assets.ImpairmentCarryingAmountNegative, ErrorCategory.BusinessRule,
                    $"القيمة الدفترية بعد الانخفاض في السطر {line.LineNumber} سالبة.",
                    nameof(ExecuteImpairmentCommand.AssetOperationId));

            if (header.ImpairmentAction == AssetImpairmentAction.Recover)
            {
                if (line.RecoveryCeiling is null)
                    return Result.Failure(
                        ErrorCodes.Assets.ImpairmentRecoveryCeilingRequired, ErrorCategory.Validation,
                        $"الاسترداد في السطر {line.LineNumber} يتطلب سقفًا.",
                        nameof(ExecuteImpairmentCommand.AssetOperationId));

                if (line.CarryingAmountAfter > line.RecoveryCeiling.Value)
                    return Result.Failure(
                        ErrorCodes.Assets.ImpairmentRecoveryExceedsCeiling, ErrorCategory.BusinessRule,
                        $"القيمة بعد الاسترداد في السطر {line.LineNumber} تتجاوز السقف.",
                        nameof(ExecuteImpairmentCommand.AssetOperationId));

                // FR-075, pleaded again from the live history: the drift between
                // line entry and execution cannot raise the ceiling's purpose —
                // the value after still may not exceed the derived ceiling (R23).
                var liveCeiling = await valuations.GetRecoveryCeilingAsync(
                    line.AssetId, operation.OperationDate, ct);
                if (line.CarryingAmountAfter > liveCeiling)
                    return Result.Failure(
                        ErrorCodes.Assets.ImpairmentRecoveryExceedsCeiling, ErrorCategory.BusinessRule,
                        $"القيمة بعد الاسترداد في السطر {line.LineNumber} تتجاوز السقف المحسوب من الموقف الحالي {liveCeiling}.",
                        nameof(ExecuteImpairmentCommand.AssetOperationId));
            }

            // The snapshot's own arithmetic: after = before ± amount.
            var expectedAfter = header.ImpairmentAction switch
            {
                AssetImpairmentAction.Recognise => line.CarryingAmountBefore - line.Amount,
                AssetImpairmentAction.Recover => line.CarryingAmountBefore + line.Amount,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(header.ImpairmentAction), header.ImpairmentAction,
                    "إجراء اهتان غير معروف.")
            };
            if (line.CarryingAmountAfter != expectedAfter)
                return Result.Failure(
                    ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                    $"القيمة الدفترية بعد المعالجة في السطر {line.LineNumber} لا تطابق القيمة قبلها مضافًا إليها المبلغ.",
                    nameof(ExecuteImpairmentCommand.AssetOperationId));
        }

        var baseCurrencyId = await context.Currencies
            .Where(c => c.IsBase && c.IsActive)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (baseCurrencyId is null)
            return Result.Failure(
                ErrorCodes.FinancialSettings.CurrencyNotFound, ErrorCategory.NotFound,
                "لا توجد عملة أساس مفعّلة لإنشاء القيد.");

        var groupIds = lines
            .Select(l => l.Asset!.AssetGroupId)
            .Distinct()
            .ToList();
        var groups = await context.AssetGroups
            .AsNoTracking()
            .Where(g => groupIds.Contains(g.Id))
            .ToListAsync(ct);

        var movements = new List<ValuationGroupMovement>(groupIds.Count);
        foreach (var groupId in groupIds)
        {
            var group = groups.FirstOrDefault(g => g.Id == groupId);
            if (group is null)
                return Result.Failure(
                    ErrorCodes.Assets.AssetGroupNotFound, ErrorCategory.NotFound,
                    "مجموعة الأصول غير موجودة.");

            var groupLines = lines.Where(l => l.Asset!.AssetGroupId == groupId);
            movements.Add(new ValuationGroupMovement(
                AssetGroupId: groupId,
                GrossDelta: 0m,
                AccumulatedDepreciationDelta: 0m,
                AccumulatedImpairmentDelta: groupLines.Sum(
                    l => l.CarryingAmountBefore - l.CarryingAmountAfter),
                AssetAccountId: group.AssetAccountId,
                AccumulatedDepreciationAccountId: group.AccumulatedDepreciationAccountId,
                AccumulatedImpairmentAccountId: group.AccumulatedImpairmentAccountId,
                DisposalAccountId: group.DisposalAccountId));
        }

        foreach (var movement in movements)
        {
            if (AssetValuationPostingLines.MissingAccount(movement) is { } missing)
                return Result.Failure(
                    ErrorCodes.Accounting.AccountNotFound, ErrorCategory.NotFound,
                    $"حساب {RoleLabel(missing)} غير مرتبط بمجموعة الأصول {movement.AssetGroupId}.");
        }

        var narration =
            $"انخفاض في قيمة الأصول — تقرير {header.ReportNumber} بتاريخ {header.ReportDate:yyyy-MM-dd}";
        var entryLines = AssetValuationPostingLines.Build(
            movements, baseCurrencyId.Value, narration);
        if (entryLines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يوجد مبلغ انخفاض للترحيل.",
                nameof(ExecuteImpairmentCommand.AssetOperationId));

        operation.ExecutedById = user.Id;
        operation.ExecutedAt = DateTimeOffset.UtcNow;

        try
        {
            operation.RequestPostingAttempt(entryLines, narration);
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر تنفيذ عملية انخفاض القيمة بسبب تعديل متزامن.");
        }

        return Result.Success();
    }

    private static string RoleLabel(ValuationAccountRole role) => role switch
    {
        ValuationAccountRole.AssetAccount => "الأصل",
        ValuationAccountRole.AccumulatedDepreciationAccount => "مجمع الإهلاك",
        ValuationAccountRole.AccumulatedImpairmentAccount => "مجمع الانخفاض",
        ValuationAccountRole.DisposalAccount => "الاستبعاد",
        _ => role.ToString()
    };
}

public class ExecuteImpairmentCommandValidator : AbstractValidator<ExecuteImpairmentCommand>
{
    public ExecuteImpairmentCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد عملية انخفاض القيمة.");
    }
}
