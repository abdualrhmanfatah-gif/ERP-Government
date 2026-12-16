using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;

/// <summary>
/// FR-038…FR-043: links one asset to a registration document. The line carries
/// exactly one internal source (FR-039), takes its asset from that source — or
/// creates the card an unregistered found item becomes (FR-039b) — declares either
/// the cost path or the valuation path (FR-041), and, for a count source, may
/// only be linked once the count is completed and its review documented
/// (FR-039d), with the per-line claim held against concurrency (FR-039c).
/// DEP-041: `MeasurementAmount` (مبلغ التقييم) is the first-recognition amount of
/// a non-purchase acquisition, not a revaluation measurement basis.
/// DEP-040: registration lines always use the active base currency; the handler
/// resolves it and no currency or rate may be supplied by the caller.
/// DEP-043: `UnitPrice` is the per-unit price; the handler derives `PurchaseCost`
/// as <c>UnitPrice × Quantity</c> from the asset card's frozen quantity.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRegistrationsPrepare)]
public record AddRegistrationLineCommand(
    int AssetOperationId,
    int? AssetId,
    int? SourceAssetReceiptLineId,
    int? SourceCountLineId,
    int? AssetGroupId,
    AssetAcquisitionType AcquisitionType,
    DateOnly? AcquisitionDate,
    int? SourcePartyId,
    string? DocumentNumber,
    decimal? PurchaseCost,
    decimal AdditionalCosts,
    decimal? MeasurementAmount,
    decimal AccumulatedDepreciation,
    decimal AccumulatedImpairment,
    decimal? ResidualValueBaseAmount,
    DateOnly? AvailableForUseDate,
    string? Notes,
    decimal? UnitPrice = null,
    int Quantity = 1) : IRequest<Result<int>>;

public class AddRegistrationLineCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService) : IRequestHandler<AddRegistrationLineCommand, Result<int>>
{
    public async Task<Result<int>> Handle(AddRegistrationLineCommand request, CancellationToken ct)
    {
        // SqlServerRetryingExecutionStrategy (enabled by Aspire's SQL Server
        // enrichment) rejects user-initiated transactions outside its own retry
        // scope, so the whole transactional unit runs through the strategy.
        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            c => ExecuteInTransactionAsync(request, c), ct);
    }

    private async Task<Result<int>> ExecuteInTransactionAsync(AddRegistrationLineCommand request, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Registration)
            return await FailAsync<int>(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية التسجيل غير موجودة", nameof(AddRegistrationLineCommand.AssetOperationId));

        if (operation.Status is AssetOperationStatus.Cancelled or AssetOperationStatus.Reversed)
            return await FailAsync<int>(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "لا يُضيف سطر إلى تسجيل ملغى أو معكوس", nameof(AddRegistrationLineCommand.AssetOperationId));

        if (operation.Status is AssetOperationStatus.Completed)
            return await FailAsync<int>(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.Conflict,
                "اكتمل التسجيل؛ لا تُضاف إليه أسطر", nameof(AddRegistrationLineCommand.AssetOperationId));

        var header = await context.AssetRegistrations
            .FirstOrDefaultAsync(r => r.AssetOperationId == request.AssetOperationId, ct);
        if (header is null)
            return await FailAsync<int>(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "رأس التسجيل غير موجود لهذه العملية", nameof(AddRegistrationLineCommand.AssetOperationId));

        if (RegistrationRules.SourceBinding(header, request.SourceAssetReceiptLineId, request.SourceCountLineId) is var sourceFailure
            && !sourceFailure.Succeeded)
        {
            return await FailAsync<int>(sourceFailure);
        }

        var baseCurrencyId = await context.Currencies
            .Where(c => c.IsBase && c.IsActive)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (baseCurrencyId is null)
            return await FailAsync<int>(
                ErrorCodes.FinancialSettings.CurrencyNotFound, ErrorCategory.NotFound,
                "لا توجد عملة أساس مفعّلة");

        if (RegistrationRules.OpeningBalances(
                header.SourceType, request.AccumulatedDepreciation, request.AccumulatedImpairment) is var openingFailure
            && !openingFailure.Succeeded)
        {
            return await FailAsync<int>(openingFailure);
        }

        // FR-103: basis amounts are never negative (R23). Checked again below once
        // the quantity-derived cost has settled.
        if (RegistrationRules.NonNegativeAmounts(
                request.PurchaseCost,
                request.AdditionalCosts,
                request.MeasurementAmount,
                request.AccumulatedDepreciation,
                request.AccumulatedImpairment,
                request.ResidualValueBaseAmount) is var amountsFailure
            && !amountsFailure.Succeeded)
        {
            return await FailAsync<int>(amountsFailure);
        }

        int? sourceLineAssetId = null;
        AssetCountLine? countLine = null;
        var isPurchase = request.AcquisitionType == AssetAcquisitionType.Purchase;
        var purchaseCost = request.PurchaseCost;
        // DEP-043: سعر الوحدة قبل الكمية؛ التكلفة تُشتق كـ UnitPrice × Quantity.
        decimal? unitPrice = request.UnitPrice;
        var additionalCosts = request.AdditionalCosts;
        var acquisitionDate = request.AcquisitionDate;
        var sourcePartyId = request.SourcePartyId;
        var documentNumber = request.DocumentNumber;

        if (request.SourceAssetReceiptLineId is int receiptLineId)
        {
            var receiptLine = await context.AssetReceiptLines
                .FirstOrDefaultAsync(l => l.Id == receiptLineId, ct);
            if (receiptLine is null)
                return await FailAsync<int>(
                    ErrorCodes.Assets.SourceNoLongerValid, ErrorCategory.NotFound,
                    "سطر الاستلام المصدر غير موجود",
                    nameof(AddRegistrationLineCommand.SourceAssetReceiptLineId));

            sourceLineAssetId = receiptLine.AssetId;

            // DEP-042: purchase fields come from the receipt operation and its
            // purchase order, never from the caller. The caller's cost is ignored.
            if (isPurchase)
            {
                var receipt = await context.AssetReceipts
                    .FirstOrDefaultAsync(r => r.AssetOperationId == receiptLine.AssetOperationId, ct);
                var receiptOperation = await context.AssetOperations
                    .FirstOrDefaultAsync(o => o.Id == receiptLine.AssetOperationId, ct);

                purchaseCost = await DeriveHistoricalCostAsync(receiptLine, ct);
                if (purchaseCost is null)
                    return await FailAsync<int>(
                        ErrorCodes.Assets.RegistrationCostPathConflict, ErrorCategory.BusinessRule,
                        "لم تُشتق تكلفة تاريخية من مستند الاستلام؛ لا يمكن تسجيل سطر الشراء",
                        nameof(AddRegistrationLineCommand.PurchaseCost));

                additionalCosts = 0m;
                acquisitionDate = receiptOperation?.OperationDate;
                sourcePartyId = receipt?.SourcePartyId;
                documentNumber = receiptOperation?.OperationNumber ?? header.DocumentNumber;

                // DEP-043: المشتق هو سعر الوحدة؛ تكلفة البطاقة = السعر × كميتها.
                unitPrice = purchaseCost;
                var receiptQuantity = receiptLine.AssetId is int receiptAssetId
                    ? await context.Assets
                        .Where(a => a.Id == receiptAssetId)
                        .Select(a => (int?)a.Quantity)
                        .FirstOrDefaultAsync(ct) ?? 1
                    : 1;
                purchaseCost = Math.Round(
                    unitPrice.Value * receiptQuantity, 2, MidpointRounding.AwayFromZero);
            }
        }

        // DEP-042: with no receipt operation, the registration header supplies the
        // document facts. The amount stays the single documented exception field.
        if (isPurchase && request.SourceAssetReceiptLineId is null)
        {
            acquisitionDate = operation.OperationDate;
            documentNumber = header.DocumentNumber ?? operation.OperationNumber;
            sourcePartyId = null;
        }

        if (request.SourceCountLineId is int countLineId)
        {
            countLine = await context.AssetCountLines
                .FirstOrDefaultAsync(l => l.Id == countLineId, ct);
            if (countLine is null)
                return await FailAsync<int>(
                    ErrorCodes.Assets.CountSourceInvalid, ErrorCategory.NotFound,
                    "سطر الجرد المصدر غير موجود",
                    nameof(AddRegistrationLineCommand.SourceCountLineId));

            var count = await context.AssetCounts
                .FirstOrDefaultAsync(c => c.AssetOperationId == countLine.AssetOperationId, ct);
            var countOperation = await context.AssetOperations
                .FirstOrDefaultAsync(o => o.Id == countLine.AssetOperationId, ct);

            // FR-039d, link time: the count must be completed and reviewed.
            if (RegistrationRules.ValidateCountSource(count, countOperation) is var countFailure
                && !countFailure.Succeeded)
            {
                return await FailAsync<int>(countFailure);
            }

            sourceLineAssetId = countLine.AssetId;
        }

        if (RegistrationRules.AssetBinding(header.SourceType, sourceLineAssetId, request.AssetId) is var assetFailure
            && !assetFailure.Succeeded)
        {
            return await FailAsync<int>(assetFailure);
        }

        var createsAssetCard = header.SourceType == AssetRegistrationSource.Count
            && countLine is not null
            && countLine.AssetId is null;

        int assetId;

        if (createsAssetCard)
        {
            if (request.AssetGroupId is not int assetGroupId || assetGroupId <= 0)
                return await FailAsync<int>(
                    ErrorCodes.Assets.AssetGroupNotFound, ErrorCategory.Validation,
                    "مجموعة الأصول مطلوبة لإنشاء بطاقة الموجود غير المسجَّل",
                    nameof(AddRegistrationLineCommand.AssetGroupId));

            if (string.IsNullOrWhiteSpace(countLine!.UnregisteredDescription))
                return await FailAsync<int>(
                    ErrorCodes.Assets.CountUnregisteredItemNeedsDescription, ErrorCategory.Validation,
                    "وصف الموجود غير المسجَّل مطلوب لإنشاء بطاقته",
                    nameof(AddRegistrationLineCommand.SourceCountLineId));

            if (countLine.PhysicalLocationId is null)
                return await FailAsync<int>(
                    ErrorCodes.Assets.CountUnregisteredItemNeedsLocation, ErrorCategory.Validation,
                    "موقع الموجود غير المسجَّل مطلوب لإنشاء بطاقته",
                    nameof(AddRegistrationLineCommand.SourceCountLineId));

            // The card starts Draft like every other creation path (asset-card
            // lifecycle decision): recognition — not the settlement of a count
            // line — is what later completes it to Active.
            var cardQuantity = request.Quantity >= 1
                ? request.Quantity
                : 1;

            var card = new Asset
            {
                Code = await sequenceService.GenerateNextNumberAsync("Asset", ct),
                Name = countLine.UnregisteredDescription,
                AssetGroupId = assetGroupId,
                LocationId = countLine.PhysicalLocationId,
                Condition = countLine.PhysicalCondition,
                SerialNumber = countLine.ObservedSerialNumber,
                Quantity = cardQuantity,
                AvailableForUseDate = request.AvailableForUseDate,
                Status = AssetAssetStatus.Draft,
                IsActive = true
            };

            context.Assets.Add(card);
            await context.SaveChangesAsync(ct);
            assetId = card.Id;
        }
        else
        {
            // Receipt/count sources carry the asset on the source line; the
            // caller may omit AssetId (the frontend does). Fall back to the
            // source line's asset so the card's quantity can still be updated.
            assetId = sourceLineAssetId ?? request.AssetId!.Value;
        }

        // DEP-043: كمية البطاقة تُجمَّد على السطر، وسعر الوحدة يُحتسب به.
        int quantity;
        if (request.Quantity >= 1)
        {
            quantity = request.Quantity;

            if (!createsAssetCard)
            {
                var asset = await context.Assets.FirstOrDefaultAsync(a => a.Id == assetId, ct);
                if (asset is not null)
                {
                    asset.Quantity = quantity;
                }
            }
        }
        else
        {
            quantity = createsAssetCard
                ? 1
                : await context.Assets
                    .Where(a => a.Id == assetId)
                    .Select(a => (int?)a.Quantity)
                    .FirstOrDefaultAsync(ct) ?? 1;
        }

        if (RegistrationRules.QuantityAndUnitPrice(quantity, unitPrice) is var quantityFailure
            && !quantityFailure.Succeeded)
        {
            return await FailAsync<int>(quantityFailure);
        }

        // DEP-042 keeps the receipt-derived cost authoritative; only a direct
        // purchase takes its cost from the declared unit price.
        if (unitPrice is decimal declaredPrice
            && isPurchase
            && request.SourceAssetReceiptLineId is null)
        {
            purchaseCost = Math.Round(
                declaredPrice * quantity, 2, MidpointRounding.AwayFromZero);
        }

        if (isPurchase
            && request.SourceAssetReceiptLineId is not null
            && unitPrice is decimal receiptPrice)
        {
            purchaseCost = Math.Round(
                receiptPrice * quantity, 2, MidpointRounding.AwayFromZero);
        }

        if (RegistrationRules.AcquisitionPath(
                request.AcquisitionType, purchaseCost, additionalCosts, request.MeasurementAmount) is var acquisitionFailure
            && !acquisitionFailure.Succeeded)
        {
            return await FailAsync<int>(acquisitionFailure);
        }

        if (RegistrationRules.CostPath(purchaseCost, additionalCosts, request.MeasurementAmount) is var pathFailure
            && !pathFailure.Succeeded)
        {
            return await FailAsync<int>(pathFailure);
        }

        if (RegistrationRules.NonNegativeAmounts(
                purchaseCost,
                additionalCosts,
                request.MeasurementAmount,
                request.AccumulatedDepreciation,
                request.AccumulatedImpairment,
                request.ResidualValueBaseAmount) is var settledAmountsFailure
            && !settledAmountsFailure.Succeeded)
        {
            return await FailAsync<int>(settledAmountsFailure);
        }

        // FR-103: the opening accumulators never exceed the recognised gross (R23).
        if (RegistrationRules.AccumulatorBounds(
                purchaseCost,
                additionalCosts,
                request.AccumulatedDepreciation,
                request.AccumulatedImpairment) is var boundsFailure
            && !boundsFailure.Succeeded)
        {
            return await FailAsync<int>(boundsFailure);
        }

        var sameDocumentAsset = await context.AssetRegistrationLines
            .AnyAsync(l => l.AssetOperationId == request.AssetOperationId && l.AssetId == assetId, ct);
        if (sameDocumentAsset)
            return await FailAsync<int>(
                ErrorCodes.Assets.RecognitionAlreadyExists, ErrorCategory.Conflict,
                "الأصل مُدرَج مسبقاً في هذا المستند",
                nameof(AddRegistrationLineCommand.AssetId));

        // FR-039c: the claim is an atomic reservation on the count line itself,
        // inside this transaction. Two concurrent attempts serialize on the row's
        // write lock — the loser sees zero affected rows and refuses, instead of two
        // registrations creating two cards for one unregistered-found line (R09).
        // The claim covers only the card-creating path: a count line that already
        // names a registered asset creates nothing and is guarded by the asset-match
        // and single-recognition rules (FR-039a, FR-040).
        if (createsAssetCard
            && !await CountLineRegistrationClaim.TryClaimAsync(
                context, countLine!.Id, request.AssetOperationId, ct))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return await FailAsync<int>(
                ErrorCodes.Assets.CountLineAlreadyRegistered, ErrorCategory.Conflict,
                "سبق أن سجّلت عملية أخرى هذا الموجود غير المسجَّل",
                nameof(AddRegistrationLineCommand.SourceCountLineId));
        }

        // The settled line names the card it created, so a cancelled registration
        // can re-link this same line to the same card later instead of creating a
        // duplicate one (asset-card lifecycle decision: reuse, never re-create).
        if (createsAssetCard)
        {
            countLine!.AssetId = assetId;
        }


        var lastLineNumber = await context.AssetRegistrationLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .OrderByDescending(l => l.LineNumber)
            .Select(l => (int?)l.LineNumber)
            .FirstOrDefaultAsync(ct);

        var line = new AssetRegistrationLine
        {
            AssetOperationId = request.AssetOperationId,
            LineNumber = (lastLineNumber ?? 0) + 1,
            AssetId = assetId,
            SourceAssetReceiptLineId = request.SourceAssetReceiptLineId,
            SourceCountLineId = request.SourceCountLineId,
            AcquisitionType = request.AcquisitionType,
            AcquisitionDate = acquisitionDate,
            SourcePartyId = sourcePartyId,
            DocumentNumber = documentNumber,
            CurrencyId = baseCurrencyId.Value,
            PurchaseCost = purchaseCost,
            UnitPrice = unitPrice,
            Quantity = quantity,
            AdditionalCosts = additionalCosts,
            MeasurementAmount = request.MeasurementAmount,
            ExchangeRate = null,
            ExchangeRateDate = null,
            BaseCurrencyId = baseCurrencyId.Value,
            AccumulatedDepreciation = request.AccumulatedDepreciation,
            AccumulatedImpairment = request.AccumulatedImpairment,
            ResidualValueBaseAmount = request.ResidualValueBaseAmount,
            AvailableForUseDate = request.AvailableForUseDate,
            Notes = request.Notes
        };

        context.AssetRegistrationLines.Add(line);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return await FailAsync<int>(
                ErrorCodes.Assets.CountLineAlreadyRegistered, ErrorCategory.Conflict,
                "سطر الجرد هذا مرتبط بتسجيل آخر",
                nameof(AddRegistrationLineCommand.SourceCountLineId));
        }

        await transaction.CommitAsync(ct);

        return Result<int>.Success(line.Id);
    }

    /// <summary>
    /// FR-042: an inventory source contributes its own historical cost — the unit
    /// cost of the movement or the net price of the order line — never the item's
    /// current average cost. Every source price is stored in the source's own unit,
    /// while a receipt line is one base unit, so the cost is normalised before the
    /// card charges it (R28: a carton costing 120 holding 12 units charges 10).
    /// </summary>
    private async Task<decimal?> DeriveHistoricalCostAsync(AssetReceiptLine receiptLine, CancellationToken ct)
    {
        if (receiptLine.SourceStockTransactionId is int stockTransactionId)
        {
            var transaction = await context.StockTransactions
                .FirstOrDefaultAsync(s => s.Id == stockTransactionId, ct);

            if (transaction is not null)
            {
                var factor = await ResolveConversionFactorAsync(transaction.ItemId, transaction.UnitId, ct);

                if (transaction.UnitCost is decimal unitCost)
                    return Math.Round(unitCost / factor, 2, MidpointRounding.AwayFromZero);

                if (transaction.TotalCost is decimal totalCost && transaction.Quantity != 0m)
                    return Math.Round(
                        totalCost / (transaction.Quantity * factor), 2, MidpointRounding.AwayFromZero);
            }
        }

        if (receiptLine.SourcePurchaseOrderDetailId is int detailId)
        {
            var detail = await context.PurchaseOrderDetails
                .FirstOrDefaultAsync(d => d.Id == detailId, ct);

            if (detail is not null)
            {
                var unitPrice = detail.NetUnitPrice ?? detail.UnitPrice;
                if (unitPrice != 0m)
                {
                    var factor = await ResolveConversionFactorAsync(detail.ItemId, detail.UnitId, ct);
                    return Math.Round(unitPrice / factor, 2, MidpointRounding.AwayFromZero);
                }

                return 0m;
            }
        }

        return null;
    }

    /// <summary>
    /// The conversion between a source's own unit and the base unit a receipt line
    /// represents: the movement's own factor, then the item's unit conversion,
    /// then the unit's conversion to base; an unconfigured unit is 1:1 (FR-030).
    /// </summary>
    private async Task<decimal> ResolveConversionFactorAsync(int itemId, int unitId, CancellationToken ct)
    {
        var itemUnit = await context.ItemUnits
            .FirstOrDefaultAsync(iu => iu.ItemId == itemId && iu.UnitId == unitId, ct);

        if (itemUnit is { ConversionFactor: > 0 })
            return itemUnit.ConversionFactor;

        var unit = await context.Units
            .FirstOrDefaultAsync(u => u.Id == unitId, ct);

        if (unit is { ConversionToBase: > 0 })
            return unit.ConversionToBase.Value;

        return 1m;
    }

    private static Task<Result<T>> FailAsync<T>(
        string code, ErrorCategory category, string message, string? target = null) =>
        Task.FromResult(Result<T>.Failure(code, category, message, target));

    private static Task<Result<T>> FailAsync<T>(Result failure) =>
        Task.FromResult(failure.To<T>());
}

public class AddRegistrationLineCommandValidator : AbstractValidator<AddRegistrationLineCommand>
{
    public AddRegistrationLineCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("عملية التسجيل مطلوبة");

        RuleFor(x => x.AcquisitionType)
            .IsInEnum().WithMessage("طريقة الحصول غير صالحة");

        RuleFor(x => x.DocumentNumber)
            .MaximumLength(100).WithMessage("رقم المستند لا يتجاوز 100 حرف");

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("الملاحظات لا تتجاوز 2000 حرف");

        RuleFor(x => x.UnitPrice)
            .GreaterThanOrEqualTo(0m).When(x => x.UnitPrice.HasValue)
            .WithMessage("سعر الوحدة لا يُقبل سالباً");
    }
}
