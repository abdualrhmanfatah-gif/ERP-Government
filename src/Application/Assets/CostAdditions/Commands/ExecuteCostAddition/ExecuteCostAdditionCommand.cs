using ERP_Government.Application.Accounting.Common.Interfaces;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using ERP_Government.Domain.FinancialSettings.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.CostAdditions.Commands.ExecuteCostAddition;

/// <summary>
/// DEP-043: the approved → posting edge of a cost addition. The base amount is frozen
/// here (rate and rate date included), the debit goes to the asset's group account and
/// the credit to the document's counter account, and the status itself waits for the
/// ledger confirmation (FR-014a).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCostAdditionsExecute)]
public record ExecuteCostAdditionCommand(int AssetOperationId) : IRequest<Result>;

public class ExecuteCostAdditionCommandHandler(
    IApplicationDbContext context,
    IUser user,
    IExchangeRateResolver exchangeRates) : IRequestHandler<ExecuteCostAdditionCommand, Result>
{
    public async Task<Result> Handle(ExecuteCostAdditionCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.CostAddition)
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionNotFound, ErrorCategory.NotFound,
                "مستند إضافة التكلفة غير موجود.",
                nameof(ExecuteCostAdditionCommand.AssetOperationId));

        if (operation.Status is AssetOperationStatus.Cancelled or AssetOperationStatus.Reversed)
            return Result.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "مستند إضافة التكلفة ملغى أو معكوس ولا يمكن تنفيذه.",
                nameof(ExecuteCostAdditionCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.Conflict,
                "نُفّذ مستند إضافة التكلفة مسبقًا.",
                nameof(ExecuteCostAdditionCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يُنفَّذ ما لم يكن معتمدًا.",
                nameof(ExecuteCostAdditionCommand.AssetOperationId));

        // FR-102 (R13): a backdated execution must not silently contradict a live
        // later effect on the same asset — the later correction is handled first.
        if (await OperationPeriodGuard.EnsureNoConflictingLaterOperationAsync(
                context, operation, ct) is { } conflict)
            return conflict;

        var header = await context.AssetCostAdditions
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionNotFound, ErrorCategory.NotFound,
                "رأس مستند إضافة التكلفة غير موجود.",
                nameof(ExecuteCostAdditionCommand.AssetOperationId));

        if (header.Amount <= 0m)
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionAmountInvalid, ErrorCategory.Validation,
                "مبلغ إضافة التكلفة يجب أن يكون أكبر من صفر.",
                nameof(ExecuteCostAdditionCommand.AssetOperationId));

        var asset = await context.Assets
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == header.AssetId, ct);
        if (asset is null)
            return Result.Failure(
                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                "الأصل المستهدف غير موجود.",
                nameof(ExecuteCostAdditionCommand.AssetOperationId));

        var group = await context.AssetGroups
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == asset.AssetGroupId, ct);
        if (group?.AssetAccountId is not int assetAccountId)
            return Result.Failure(
                ErrorCodes.Accounting.AccountNotFound, ErrorCategory.NotFound,
                $"حساب الأصل غير مرتبط بمجموعة الأصول {group?.Code ?? string.Empty}.");

        var baseCurrencyId = await context.Currencies
            .Where(c => c.IsBase && c.IsActive)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (baseCurrencyId is null)
            return Result.Failure(
                ErrorCodes.FinancialSettings.CurrencyNotFound, ErrorCategory.NotFound,
                "لا توجد عملة أساس مفعّلة لإنشاء القيد.");

        // FR-047: freeze the rate and its date once, at execution.
        if (header.CurrencyId == baseCurrencyId.Value)
        {
            header.ExchangeRate = 1m;
            header.ExchangeRateDate = null;
        }
        else
        {
            var effectiveDate = header.DocumentDate ?? operation.OperationDate;
            var effective = await exchangeRates.GetEffectiveRateAsync(
                baseCurrencyId.Value, header.CurrencyId, effectiveDate,
                ExchangeRateType.Official, ct);

            if (effective is null)
                return Result.Failure(
                    ErrorCodes.Assets.CostAdditionExchangeRateRequired, ErrorCategory.NotFound,
                    $"لا يوجد سعر صرف للعملة بتاريخ {effectiveDate:yyyy-MM-dd}.",
                    nameof(ExecuteCostAdditionCommand.AssetOperationId));

            header.ExchangeRate = effective.Rate;
            header.ExchangeRateDate = effective.ResolvedRateDate;
        }

        var amountBase = Math.Round(
            header.Amount * header.ExchangeRate!.Value, 2, MidpointRounding.AwayFromZero);
        if (amountBase <= 0m)
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionAmountInvalid, ErrorCategory.Validation,
                "المبلغ بعد التحويل إلى العملة الأساسية يجب أن يكون أكبر من صفر.",
                nameof(ExecuteCostAdditionCommand.AssetOperationId));

        header.AmountBase = amountBase;

        var narration =
            $"إضافة تكلفة — {operation.OperationNumber} على الأصل {asset.Code}";
        var entryLines = AssetValuationPostingLines.BuildCostAddition(
            assetAccountId, header.CounterAccountId, amountBase, baseCurrencyId.Value, narration);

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
                "تعذّر تنفيذ مستند إضافة التكلفة بسبب تعديل متزامن.");
        }

        return Result.Success();
    }
}

public class ExecuteCostAdditionCommandValidator : AbstractValidator<ExecuteCostAdditionCommand>
{
    public ExecuteCostAdditionCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد مستند إضافة التكلفة.");
    }
}
