using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Disposals.Common;

/// <summary>
/// The rules the disposal draft and the disposal execution share: whole-asset
/// disposal (FR-057) and the proceeds inputs the conversion needs (FR-060).
/// </summary>
internal static class DisposalRules
{
    /// <summary>
    /// FR-057: an asset may sit in at most one effective disposal — one still
    /// being prepared, sent, approved, or already carried out. A cancelled or
    /// reversed document frees the asset again, and <paramref
    /// name="excludeOperationId"/> is the document asking right now.
    /// </summary>
    public static async Task<bool> DisposedElsewhereAsync(
        IApplicationDbContext context,
        int assetId,
        int excludeOperationId,
        CancellationToken ct) =>
        await context.AssetDisposalLines.AnyAsync(
            l => l.AssetId == assetId
                && l.AssetOperationId != excludeOperationId
                && context.AssetOperations.Any(o => o.Id == l.AssetOperationId
                    && (o.Status == AssetOperationStatus.Draft
                        || o.Status == AssetOperationStatus.Submitted
                        || o.Status == AssetOperationStatus.Approved
                        || o.Status == AssetOperationStatus.Completed)),
            ct);

    /// <summary>
    /// The proceeds inputs a sale line must carry, or the first refusal:
    /// a negative amount is refused outright, and a real proceeds figure demands
    /// both the currency it is stated in and the rate that fixes it (FR-060).
    /// </summary>
    public static Result? CheckProceeds(DisposalLineInput line, string fieldName) =>
        CheckProceeds(line.SaleProceeds, line.SaleCurrencyId, line.ExchangeRateToBase,
            line.DisposalCostBase, fieldName);

    /// <summary>The stored-row form, re-checked at execution.</summary>
    public static Result? CheckProceeds(
        decimal? saleProceeds,
        int? saleCurrencyId,
        decimal? exchangeRateToBase,
        decimal disposalCostBase,
        string fieldName)
    {
        if (saleProceeds is < 0m)
            return Result.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "حصيلة البيع لا يمكن أن تكون سالبة.", fieldName);

        if (disposalCostBase < 0m)
            return Result.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "تكلفة الاستبعاد لا يمكن أن تكون سالبة.", fieldName);

        if (saleProceeds is not > 0m)
            return null;

        if (saleCurrencyId is null)
            return Result.Failure(
                ErrorCodes.Assets.DisposalSaleCurrencyRequired, ErrorCategory.Validation,
                "حصيلة البيع تتطلب تحديد عملة البيع.", fieldName);

        if (exchangeRateToBase is not > 0m)
            return Result.Failure(
                ErrorCodes.Assets.DisposalExchangeRateRequired, ErrorCategory.Validation,
                "حصيلة البيع تتطلب سعر تحويل ثابتًا إلى العملة الأساسية.", fieldName);

        return null;
    }

    /// <summary>FR-060: base-currency proceeds, or an explicit zero when there are none.</summary>
    public static decimal ProceedsBase(decimal? saleProceeds, decimal? exchangeRateToBase) =>
        saleProceeds is not > 0m
            ? 0m
            : Math.Round(saleProceeds.Value * exchangeRateToBase!.Value, 2, MidpointRounding.AwayFromZero);
}
