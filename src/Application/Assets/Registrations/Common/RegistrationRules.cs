using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Registrations.Common;

/// <summary>
/// The registration rules that must hold when a line is linked and again when the
/// operation executes (FR-039…FR-046), stated once so both edges answer
/// identically. Every rule returns a failure <see cref="Result"/>, or success.
/// </summary>
public static class RegistrationRules
{
    /// <summary>Converts a rule failure into the generic result the caller returns.</summary>
    public static Result<T> To<T>(this Result failure) =>
        Result<T>.Failure(
            failure.Code ?? ErrorCodes.Request.ValidationFailed,
            failure.Category ?? ErrorCategory.BusinessRule,
            failure.Message ?? string.Empty,
            failure.Target);

    /// <summary>FR-039: exactly one internal source, and it is the header's own.</summary>
    public static Result SourceBinding(
        AssetRegistration header,
        int? sourceAssetReceiptLineId,
        int? sourceCountLineId)
    {
        var hasReceiptSource = sourceAssetReceiptLineId.HasValue;
        var hasCountSource = sourceCountLineId.HasValue;

        if (hasReceiptSource && hasCountSource)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationSourceConflicted, ErrorCategory.Validation,
                "لا يمكن أن يجتمع مصدر الاستلام ومصدر الجرد في سطر التسجيل نفسه",
                nameof(AssetRegistrationLine.SourceAssetReceiptLineId));

        var expectsReceiptSource = header.SourceType == AssetRegistrationSource.Receipt;
        var expectsCountSource = header.SourceType == AssetRegistrationSource.Count;

        if (hasReceiptSource != expectsReceiptSource || hasCountSource != expectsCountSource)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationSourceMismatch, ErrorCategory.Validation,
                "مصدر السطر لا يطابق نوع مصدر التسجيل",
                nameof(AssetRegistrationLine.SourceAssetReceiptLineId));

        return Result.Success();
    }

    /// <summary>
    /// FR-039a/FR-039b: the line's asset is the source's asset; an unregistered found
    /// item takes a card this line creates; an opening or direct line names an
    /// existing card.
    /// </summary>
    /// <param name="sourceLineAssetId">
    /// The asset bound to the internal source, or null when the source has none —
    /// an unregistered found count line — or when the source is opening/direct.
    /// </param>
    public static Result AssetBinding(
        AssetRegistrationSource sourceType,
        int? sourceLineAssetId,
        int? requestedAssetId)
    {
        if (sourceType is AssetRegistrationSource.OpeningBalance or AssetRegistrationSource.Direct)
        {
            if (requestedAssetId is not int existingAssetId || existingAssetId <= 0)
                return Result.Failure(
                    ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                    "بطاقة الأصل مطلوبة في سطر التسجيل الافتتاحي أو المباشر",
                    nameof(AssetRegistrationLine.AssetId));

            return Result.Success();
        }

        if (sourceType == AssetRegistrationSource.Count && sourceLineAssetId is null)
        {
            if (requestedAssetId is not null)
                return Result.Failure(
                    ErrorCodes.Assets.RegistrationAssetMismatch, ErrorCategory.Validation,
                    "يُنشأ أصل جديد للموجود غير المسجَّل في الجرد، ولا يُنسب إليه أصل موجود",
                    nameof(AssetRegistrationLine.AssetId));

            return Result.Success();
        }

        if (sourceLineAssetId is not int sourceAssetId)
            return Result.Failure(
                ErrorCodes.Assets.SourceNoLongerValid, ErrorCategory.BusinessRule,
                "لم يُنشأ أصل لسطر المصدر بعد؛ نفّذ المستند المصدري أولًا",
                nameof(AssetRegistrationLine.AssetId));

        if (requestedAssetId is int requested && requested != sourceAssetId)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationAssetMismatch, ErrorCategory.Validation,
                "الأصل في سطر التسجيل لا يطابق الأصل المرتبط بمصدره",
                nameof(AssetRegistrationLine.AssetId));

        return Result.Success();
    }

    /// <summary>
    /// FR-041: the cost path or the valuation path, never both and never neither.
    /// DEP-041: `MeasurementAmount` (مبلغ التقييم) is the first-recognition amount of a
    /// non-purchase acquisition, not a revaluation measurement basis.
    /// </summary>
    public static Result CostPath(
        decimal? purchaseCost,
        decimal additionalCosts,
        decimal? measurementAmount)
    {
        var hasCostPath = purchaseCost.HasValue || additionalCosts != 0m;
        var hasMeasurementPath = measurementAmount.HasValue;

        if (hasCostPath && hasMeasurementPath)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationCostPathConflict, ErrorCategory.Validation,
                "لا يجوز جمع مسار التكلفة مع مسار التقييم في السطر نفسه",
                nameof(AssetRegistrationLine.MeasurementAmount));

        if (!hasCostPath && !hasMeasurementPath)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationCostPathConflict, ErrorCategory.Validation,
                "يجب تحديد مسار التكلفة أو مسار التقييم في السطر",
                nameof(AssetRegistrationLine.PurchaseCost));

        return Result.Success();
    }

    /// <summary>
    /// DEP-042: the acquisition type selects the value path. Purchase takes the
    /// cost path derived from the receipt/purchase order; every other acquisition
    /// takes مبلغ التقييم (MeasurementAmount) supplied by the user. No path selector
    /// exists in the UI. Stated once so link time and execution answer identically.
    /// </summary>
    public static Result AcquisitionPath(
        AssetAcquisitionType acquisitionType,
        decimal? purchaseCost,
        decimal additionalCosts,
        decimal? measurementAmount)
    {
        var hasCostPath = purchaseCost.HasValue || additionalCosts != 0m;

        if (acquisitionType == AssetAcquisitionType.Purchase && measurementAmount.HasValue)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationCostPathConflict, ErrorCategory.Validation,
                "نوع الاقتناء «شراء» لا يقبل مبلغ التقييم",
                nameof(AssetRegistrationLine.MeasurementAmount));

        if (acquisitionType != AssetAcquisitionType.Purchase && hasCostPath)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationCostPathConflict, ErrorCategory.Validation,
                "نوع الاقتناء هذا لا يقبل تكلفة الشراء أو التكاليف الإضافية",
                nameof(AssetRegistrationLine.PurchaseCost));

        if (acquisitionType != AssetAcquisitionType.Purchase && !measurementAmount.HasValue)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationCostPathConflict, ErrorCategory.Validation,
                "مبلغ التقييم مطلوب لهذا النوع من الاقتناء",
                nameof(AssetRegistrationLine.MeasurementAmount));

        return Result.Success();
    }

    /// <summary>FR-046: opening accumulators belong to an opening registration only.</summary>
    public static Result OpeningBalances(
        AssetRegistrationSource sourceType,
        decimal accumulatedDepreciation,
        decimal accumulatedImpairment)
    {
        if (sourceType != AssetRegistrationSource.OpeningBalance
            && (accumulatedDepreciation != 0m || accumulatedImpairment != 0m))
        {
            return Result.Failure(
                ErrorCodes.Assets.RegistrationOpeningBalancesNotAllowed, ErrorCategory.Validation,
                "مجمعات الإهلاك والانخفاض الافتتاحية لا تُقبل إلا في التسجيل الافتتاحي",
                nameof(AssetRegistrationLine.AccumulatedDepreciation));
        }

        return Result.Success();
    }

    /// <summary>
    /// FR-103: every basis amount is non-negative — only the signed fields
    /// (revaluation difference, gain/loss, effect differences, net proceeds,
    /// signed currency rate) may go below zero. Rejected one at a time so the
    /// message names the exact field (FR-108: stated once for both edges).
    /// </summary>
    public static Result NonNegativeAmounts(
        decimal? purchaseCost,
        decimal additionalCosts,
        decimal? measurementAmount,
        decimal accumulatedDepreciation,
        decimal accumulatedImpairment,
        decimal? residualValueBaseAmount)
    {
        if (purchaseCost < 0m)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNegativeAmount, ErrorCategory.Validation,
                "تكلفة الشراء لا تُقبل سالبة.",
                nameof(AssetRegistrationLine.PurchaseCost));

        if (additionalCosts < 0m)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNegativeAmount, ErrorCategory.Validation,
                "تكاليف الإضافة لا تُقبل سالبة.",
                nameof(AssetRegistrationLine.AdditionalCosts));

        if (measurementAmount < 0m)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNegativeAmount, ErrorCategory.Validation,
                "مبلغ التقييم لا يُقبل سالباً.",
                nameof(AssetRegistrationLine.MeasurementAmount));

        if (accumulatedDepreciation < 0m)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNegativeAmount, ErrorCategory.Validation,
                "مجمع الإهلاك الافتتاحي لا يُقبل سالبًا.",
                nameof(AssetRegistrationLine.AccumulatedDepreciation));

        if (accumulatedImpairment < 0m)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNegativeAmount, ErrorCategory.Validation,
                "مجمع الانخفاض الافتتاحي لا يُقبل سالبًا.",
                nameof(AssetRegistrationLine.AccumulatedImpairment));

        if (residualValueBaseAmount < 0m)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNegativeAmount, ErrorCategory.Validation,
                "القيمة المتبقية لا تُقبل سالبة.",
                nameof(AssetRegistrationLine.ResidualValueBaseAmount));

        return Result.Success();
    }

    /// <summary>
    /// FR-103: the opened accumulators never exceed the recognised gross on the
    /// cost path — book would be negative before any depreciation run. The
    /// valuation path offers no gross field, so the bound is skipped there.
    /// </summary>
    public static Result AccumulatorBounds(
        decimal? purchaseCost,
        decimal additionalCosts,
        decimal accumulatedDepreciation,
        decimal accumulatedImpairment)
    {
        if (purchaseCost is null && additionalCosts == 0m)
            return Result.Success();

        var gross = (purchaseCost ?? 0m) + additionalCosts;
        if (accumulatedDepreciation + accumulatedImpairment > gross)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationAccumulatorExceedsCost, ErrorCategory.BusinessRule,
                "المجمعات الافتتاحية تتجاوز التكلفة المعترف بها.",
                nameof(AssetRegistrationLine.AccumulatedDepreciation));

        return Result.Success();
    }

    /// <summary>
    /// DEP-043: the card's quantity is a positive integer, and a declared unit price
    /// cannot be negative — <c>PurchaseCost = UnitPrice × Quantity</c> is derived by
    /// the handler from these two, never supplied alongside them.
    /// </summary>
    public static Result QuantityAndUnitPrice(int quantity, decimal? unitPrice)
    {
        if (quantity < 1)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationQuantityInvalid, ErrorCategory.Validation,
                "كمية الأصل يجب أن تكون 1 على الأقل.",
                nameof(AssetRegistrationLine.Quantity));

        if (unitPrice < 0m)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNegativeAmount, ErrorCategory.Validation,
                "سعر الوحدة لا يُقبل سالباً.",
                nameof(AssetRegistrationLine.UnitPrice));

        return Result.Success();
    }

    /// <summary>FR-043: an opening balance enters in the base currency.</summary>
    public static Result OpeningCurrency(
        AssetRegistrationSource sourceType,
        int currencyId,
        int baseCurrencyId)
    {
        if (sourceType == AssetRegistrationSource.OpeningBalance && currencyId != baseCurrencyId)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationOpeningCurrencyInvalid, ErrorCategory.Validation,
                "الرصيد الافتتاحي يُقيَّد بعملة الأساس",
                nameof(AssetRegistrationLine.CurrencyId));

        return Result.Success();
    }

    /// <summary>
    /// FR-039d: a count source is usable only once the count is completed and its
    /// review is documented; an invalid, reversed, or cancelled count is rejected.
    /// </summary>
    public static Result ValidateCountSource(AssetCount? count, AssetOperation? countOperation)
    {
        if (count is null || countOperation is null)
            return Result.Failure(
                ErrorCodes.Assets.CountSourceInvalid, ErrorCategory.NotFound,
                "سطر الجرد المصدر غير موجود");

        if (countOperation.Status is AssetOperationStatus.Cancelled or AssetOperationStatus.Reversed)
            return Result.Failure(
                ErrorCodes.Assets.CountSourceInvalid, ErrorCategory.BusinessRule,
                "عملية الجرد المصدر ملغاة أو معكوسة");

        if (countOperation.Status != AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.CountSourceNotCompleted, ErrorCategory.BusinessRule,
                "لا يُربط التسجيل بجرد قبل إكماله");

        if (count.ReviewedById is null || count.ReviewedAt is null)
            return Result.Failure(
                ErrorCodes.Assets.CountSourceNotReviewed, ErrorCategory.BusinessRule,
                "مراجعة الجرد غير موثقة؛ التوثيق شرط للربط");

        return Result.Success();
    }
}
