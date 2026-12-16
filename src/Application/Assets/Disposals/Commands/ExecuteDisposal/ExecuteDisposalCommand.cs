using ERP_Government.Application.Assets.Disposals.Common;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using FluentValidation;

namespace ERP_Government.Application.Assets.Disposals.Commands.ExecuteDisposal;

/// <summary>
/// FR-058, FR-059, FR-061: the approved → posting edge of a disposal. The
/// snapshot is frozen from the projection as of the disposal date, once
/// depreciation has been accrued to that date (FR-058), and the result is
/// computed from the three stored terms with the disposal cost read exactly
/// once (FR-059, FR-060a). The entry removes the gross amount and both
/// accumulators from the balance and balances on the group's disposal account;
/// proceeds are recorded but never assumed collected (FR-061, FR-062). The
/// status itself waits for the ledger confirmation (FR-014a).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDisposalsExecute)]
public record ExecuteDisposalCommand(int AssetOperationId) : IRequest<Result>;

public class ExecuteDisposalCommandHandler(
    IApplicationDbContext context,
    IAssetValuationService valuations,
    IUser user) : IRequestHandler<ExecuteDisposalCommand, Result>
{
    public async Task<Result> Handle(ExecuteDisposalCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Disposal)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية الاستبعاد غير موجودة.", nameof(ExecuteDisposalCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Cancelled)
            return Result.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "عملية الاستبعاد ملغاة ولا يمكن تنفيذها.", nameof(ExecuteDisposalCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.Conflict,
                "نُفّذت عملية الاستبعاد مسبقًا.", nameof(ExecuteDisposalCommand.AssetOperationId));

        // Stricter than the other valuations: the ledger effect is idempotent by
        // attempt number, but a second execution would rewrite the frozen
        // snapshot the entry was built from.
        if (operation.ExecutedById is not null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.Conflict,
                "سُبق تنفيذ هذه العملية.", nameof(ExecuteDisposalCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يُنفَّذ ما لم يكن معتمدًا.", nameof(ExecuteDisposalCommand.AssetOperationId));

        // FR-102 (R13): a backdated execution must not silently contradict a live
        // later effect on the same asset — the later correction is handled first.
        if (await OperationPeriodGuard.EnsureNoConflictingLaterOperationAsync(
                context, operation, ct) is { } disposalConflict)
            return disposalConflict;

        var header = await context.AssetDisposals
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "رأس الاستبعاد غير موجود لهذه العملية.", nameof(ExecuteDisposalCommand.AssetOperationId));

        if (string.IsNullOrWhiteSpace(header.DecisionReference))
            return Result.Failure(
                ErrorCodes.Assets.DisposalDecisionReferenceRequired, ErrorCategory.Validation,
                "مرجع قرار الاستبعاد إلزامي.", nameof(ExecuteDisposalCommand.AssetOperationId));

        var lines = await context.AssetDisposalLines
            .Where(l => l.AssetOperationId == operation.Id)
            .Include(l => l.Asset)
            .OrderBy(l => l.LineNumber)
            .ToListAsync(ct);
        if (lines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ استبعاد دون أسطر.", nameof(ExecuteDisposalCommand.AssetOperationId));

        var assetIds = lines.Select(l => l.AssetId).Distinct().ToList();
        var carryingAmounts = await valuations.GetValuesAsync(
            assetIds, operation.OperationDate, ct);

        var groupIds = lines
            .Where(l => l.Asset is not null)
            .Select(l => l.Asset!.AssetGroupId)
            .Distinct()
            .ToList();
        var groups = await context.AssetGroups
            .Where(g => groupIds.Contains(g.Id))
            .ToDictionaryAsync(g => g.Id, ct);

        foreach (var line in lines)
        {
            if (line.Asset is null)
                return Result.Failure(
                    ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                    $"الأصل في السطر {line.LineNumber} غير موجود.",
                    nameof(ExecuteDisposalCommand.AssetOperationId));

            // FR-059/FR-060a: the stored result must already be the three-term
            // formula — if it is not, a cost was deducted twice somewhere.
            if (line.GainOrLoss
                != line.SaleProceedsBase - line.DisposalCostBase - line.BookValueAtDisposal)
                return Result.Failure(
                    ErrorCodes.Assets.DisposalCostDeductedTwice, ErrorCategory.BusinessRule,
                    $"نتيجة الاستبعاد في السطر {line.LineNumber} لا تساوي الحصيلة ناقص التكلفة ناقص القيمة الدفترية؛ ربما خُصمت التكلفة مرتين.",
                    nameof(ExecuteDisposalCommand.AssetOperationId));

            // FR-057: re-checked from the other documents, not only at the draft.
            if (await DisposalRules.DisposedElsewhereAsync(
                    context, line.AssetId, excludeOperationId: operation.Id, ct))
                return Result.Failure(
                    ErrorCodes.Assets.DisposalMustBeWholeAsset, ErrorCategory.BusinessRule,
                    $"الأصل في السطر {line.LineNumber} مستبعد بالفعل في مستند ساري.",
                    nameof(ExecuteDisposalCommand.AssetOperationId));

            if (!groups.TryGetValue(line.Asset.AssetGroupId, out var group))
                return Result.Failure(
                    ErrorCodes.Assets.AssetGroupNotFound, ErrorCategory.NotFound,
                    $"مجموعة الأصل في السطر {line.LineNumber} غير موجودة.");

            carryingAmounts.TryGetValue(line.AssetId, out var valuation);
            valuation ??= new AssetValuation(
                HasRecognizedSource: false, RegistrationSource: null,
                InitialRecognitionDate: null, BaseCurrencyId: null,
                GrossRegistrationAmount: 0m, NetCostAddition: 0m, NetRevaluation: 0m,
                AccumulatedDepreciation: 0m, AccumulatedImpairment: 0m,
                CurrentValue: 0m, LastDepreciationDate: null,
                IsFullyDepreciated: false, HasPendingPosting: false);

            // FR-058: the snapshot is only as good as the accrual behind it.
            if (group.IsDepreciable
                && valuation.HasRecognizedSource
                && !valuation.IsFullyDepreciated
                && (valuation.LastDepreciationDate ?? valuation.InitialRecognitionDate) is { } lastAccrual
                && lastAccrual < operation.OperationDate)
                return Result.Failure(
                    ErrorCodes.Assets.DisposalDepreciationNotAccrued, ErrorCategory.BusinessRule,
                    $"الإهلاك المستحق حتى تاريخ الاستبعاد في السطر {line.LineNumber} لم يُحتسب بعد؛ احتسب الإهلاك أولًا.",
                    nameof(ExecuteDisposalCommand.AssetOperationId));

            if (DisposalRules.CheckProceeds(
                    line.SaleProceeds, line.SaleCurrencyId, line.ExchangeRateToBase,
                    line.DisposalCostBase, nameof(ExecuteDisposalCommand.AssetOperationId)) is { } failure)
                return failure;

            // FR-058: freeze the carrying amount as of the disposal date.
            var grossAmount = valuation.GrossRegistrationAmount
                + valuation.NetCostAddition
                + valuation.NetRevaluation;
            if (grossAmount < 0m
                || valuation.AccumulatedDepreciation < 0m
                || valuation.AccumulatedImpairment < 0m)
                return Result.Failure(
                    ErrorCodes.Request.ValidationFailed, ErrorCategory.BusinessRule,
                    $"لقطة الاستبعاد في السطر {line.LineNumber} تحتوي مبالغ سالبة غير مسموحة.",
                    nameof(ExecuteDisposalCommand.AssetOperationId));

            // The disposal cost is read once here and never again: every result
            // below subtracts this same local, so it cannot be deducted twice
            // (FR-059, FR-060a).
            var cost = line.DisposalCostBase;

            line.GrossAmountAtDisposal = grossAmount;
            line.AccumulatedDepreciationAtDisposal = valuation.AccumulatedDepreciation;
            line.AccumulatedImpairmentAtDisposal = valuation.AccumulatedImpairment;
            line.BookValueAtDisposal = grossAmount
                - valuation.AccumulatedDepreciation
                - valuation.AccumulatedImpairment;
            line.SaleProceedsBase = DisposalRules.ProceedsBase(
                line.SaleProceeds, line.ExchangeRateToBase);
            line.NetProceedsBase = line.SaleProceedsBase - cost;
            line.GainOrLoss = line.SaleProceedsBase - cost - line.BookValueAtDisposal;
        }

        var baseCurrencyId = await context.Currencies
            .Where(c => c.IsBase && c.IsActive)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (baseCurrencyId is null)
            return Result.Failure(
                ErrorCodes.FinancialSettings.CurrencyNotFound, ErrorCategory.NotFound,
                "لا توجد عملة أساس مفعّلة لإنشاء القيد.");

        var movements = lines
            .GroupBy(l => l.Asset!.AssetGroupId)
            .Select(g =>
            {
                var group = groups[g.Key];
                return new ValuationGroupMovement(
                    AssetGroupId: g.Key,
                    GrossDelta: -g.Sum(l => l.GrossAmountAtDisposal),
                    AccumulatedDepreciationDelta: -g.Sum(l => l.AccumulatedDepreciationAtDisposal),
                    AccumulatedImpairmentDelta: -g.Sum(l => l.AccumulatedImpairmentAtDisposal),
                    AssetAccountId: group.AssetAccountId,
                    AccumulatedDepreciationAccountId: group.AccumulatedDepreciationAccountId,
                    AccumulatedImpairmentAccountId: group.AccumulatedImpairmentAccountId,
                    DisposalAccountId: group.DisposalAccountId);
            })
            .ToList();

        foreach (var movement in movements)
        {
            if (AssetValuationPostingLines.MissingAccount(movement) is { } missing)
                return Result.Failure(
                    ErrorCodes.Accounting.AccountNotFound, ErrorCategory.NotFound,
                    $"حساب {RoleLabel(missing)} غير مرتبط بمجموعة الأصول.");
        }

        var narration =
            $"استبعاد — قرار {header.DecisionReference} بتاريخ {operation.OperationDate:yyyy-MM-dd}";
        var entryLines = AssetValuationPostingLines.Build(
            movements, baseCurrencyId.Value, narration);
        if (entryLines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يوجد رصيد مستبعد للترحيل.",
                nameof(ExecuteDisposalCommand.AssetOperationId));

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
                "تعذّر تنفيذ عملية الاستبعاد بسبب تعديل متزامن.");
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

public class ExecuteDisposalCommandValidator : AbstractValidator<ExecuteDisposalCommand>
{
    public ExecuteDisposalCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد عملية الاستبعاد.");
    }
}
