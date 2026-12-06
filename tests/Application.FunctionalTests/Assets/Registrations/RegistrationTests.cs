using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Receipts.Commands.AddReceiptLine;
using ERP_Government.Application.Assets.Receipts.Commands.CreateReceipt;
using ERP_Government.Application.Assets.Receipts.Commands.ExecuteReceipt;
using ERP_Government.Application.Assets.Receipts.Commands.RecordInspection;
using ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;
using ERP_Government.Application.Assets.Registrations.Commands.CreateRegistration;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
using ERP_Government.Application.Assets.Counts.Commands.CompleteCount;
using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Assets.Counts.Commands.ReviewCount;
using ERP_Government.Application.Assets.Counts.Commands.StartCount;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP_Government.Application.FunctionalTests.Assets.Registrations;

/// <summary>
/// T069 / FR-023…FR-050: the four registration sources behave as one path — a
/// receipt-sourced line registers the card its inspection accepted, an opening
/// balance may carry the fully depreciated case, a foreign currency line freezes
/// its rate, and every ledger-producing registration posts one recognition whose
/// legs quote only base amounts — while a second effective recognition of an
/// already-recognised asset never lands.
/// </summary>
[Ignore("""
not executed in this pass: the environment skipped the SQL Server-backed
Application.FunctionalTests run. The files compile with the suite and follow the
fixtures the executed tests use (AssetTestFixtures / receipts / operations).
Spec 065, later Docker-enabled pass.
""")]
[TestFixture]
public class RegistrationTests : TestBase
{
    private const string PreparerLogin = "assets.registration.preparer@local";
    private const string ApproverLogin = "assets.registration.approver@local";

    private static readonly DateOnly OperationDate = new(2025, 1, 15);

    private int _baseCurrencyId;
    private int _usaDollarCurrencyId;
    private int _assetGroupId;
    private int _assetAccountId;
    private int _accumulatedDepreciationAccountId;
    private int _counterAccountId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();
        AssetTestFixtures.ResetPreparedUsers();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await AssetTestFixtures.EnsureAssetSequenceAsync();
        await EnsureJournalEntrySequenceAsync();

        _baseCurrencyId = await SeedCurrencyAsync("SAR", isBase: true);
        _usaDollarCurrencyId = await SeedCurrencyAsync("USD", isBase: false);
        await SeedOpenYearWithPeriodsAsync();

        var (assetAccountId, counterAccountId, accumDepAccountId, accumImpairmentAccountId) =
            await SeedLedgerAccountsAsync();
        _assetAccountId = assetAccountId;
        _counterAccountId = counterAccountId;
        _accumulatedDepreciationAccountId = accumDepAccountId;
        _assetGroupId = await SeedGroupAsync(
            assetAccountId, accumDepAccountId, accumImpairmentAccountId);
    }

    [Test]
    public async Task Registration_by_receipt_source_accepts_one_recognition_and_posts_one_entry()
    {
        var (receiptOperationId, receiptLineId, assetId) = await ReceiveOneCardAsync();

        await RunAsPreparerAsync();
        var registered = await TestApp.SendAsync(new CreateRegistrationCommand(
            OperationDate: OperationDate,
            SourceType: AssetRegistrationSource.Receipt,
            AccountingMode: AccountingMode.CreateEntry,
            CounterAccountId: _counterAccountId,
            DocumentNumber: null,
            Notes: "تسجيل أصل مستلم بشراء مباشر"));
        registered.Succeeded.ShouldBeTrue($"{registered.Code}: {string.Join(", ", registered.Errors)}");
        var operationId = registered.Value!;

        var line = await TestApp.SendAsync(new AddRegistrationLineCommand(
            AssetOperationId: operationId,
            AssetId: assetId,
            SourceAssetReceiptLineId: receiptLineId,
            SourceCountLineId: null,
            AssetGroupId: null,
            AcquisitionType: AssetAcquisitionType.Purchase,
            AcquisitionDate: OperationDate,
            SourcePartyId: null,
            DocumentNumber: "وثيقة تسجيل الاستلام",
            CurrencyId: _baseCurrencyId,
            PurchaseCost: null,
            AdditionalCosts: 0m,
            MeasurementAmount: null,
            ExchangeRate: null,
            ExchangeRateDate: null,
            AccumulatedDepreciation: 0m,
            AccumulatedImpairment: 0m,
            ResidualValueBaseAmount: null,
            AvailableForUseDate: OperationDate,
            Notes: null));
        line.Succeeded.ShouldBeTrue($"{line.Code}: {string.Join(", ", line.Errors)}");

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        await SubmitAsync(operationId, operation!.RowVersion);

        await RunAsApproverAsync();
        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        await ApproveAsync(operationId, operation!.RowVersion);

        await RunAsPreparerAsync();
        var execute = await TestApp.SendAsync(new ExecuteRegistrationCommand(operationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        await WaitForLedgerCompletionAsync(operationId);

        // FR-044: exactly one recognition for the received asset, at the PO price.
        var registrationLines = await TestApp.WhereAsync<AssetRegistrationLine>(
            l => l.AssetId == assetId);
        registrationLines.Count.ShouldBe(1);
        registrationLines[0].RecognizedCost.ShouldBe(100m);

        var card = await TestApp.FindAsync<Asset>(assetId);
        card.ShouldNotBeNull();
        card!.Status.ShouldBe(AssetAssetStatus.Active);

        // FR-044/FR-047: the posted entry carries exactly the recognised cost.
        var links = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.AssetOperationId == operationId
                && l.LinkPurpose == AssetJournalLinkPurpose.ProducedEntry);
        links.Count.ShouldBe(1);
        links[0].JournalEntryType.ShouldBe(AssetJournalEntryType.Recognition);

        var entryLines = await TestApp.WhereAsync<JournalEntryLine>(
            l => l.JournalEntryId == links[0].JournalEntryId);
        entryLines.Sum(l => l.Debit).ShouldBe(entryLines.Sum(l => l.Credit));
        entryLines.Where(l => l.AccountId == _assetAccountId)
            .Sum(l => l.Debit).ShouldBe(100m);
        entryLines.Sum(l => l.Debit * l.ExchangeRate).ShouldBe(100m);

        var original = await TestApp.FindAsync<AssetOperation>(operationId);
        original!.Status.ShouldBe(AssetOperationStatus.Completed);
    }

    [Test]
    public async Task Opening_registration_of_an_already_recognized_asset_is_rejected()
    {
        var (_, _, assetId) = await ReceiveOneCardAsync();
        await RegisterDirectlyAsync(assetId, _baseCurrencyId, 120m, rate: null);

        await RunAsPreparerAsync();
        var opening = await TestApp.SendAsync(new CreateRegistrationCommand(
            OperationDate: OperationDate,
            SourceType: AssetRegistrationSource.OpeningBalance,
            AccountingMode: AccountingMode.CreateEntry,
            CounterAccountId: _counterAccountId,
            DocumentNumber: null,
            Notes: "افتتاحي ثانٍ لنفس الأصل"));

        opening.Succeeded.ShouldBeTrue($"{opening.Code}: {string.Join(", ", opening.Errors)}");
        var openingOperationId = opening.Value!;

        var line = await TestApp.SendAsync(new AddRegistrationLineCommand(
            AssetOperationId: openingOperationId,
            AssetId: assetId,
            SourceAssetReceiptLineId: null,
            SourceCountLineId: null,
            AssetGroupId: null,
            AcquisitionType: AssetAcquisitionType.Purchase,
            AcquisitionDate: null,
            SourcePartyId: null,
            DocumentNumber: null,
            CurrencyId: _baseCurrencyId,
            PurchaseCost: 120m,
            AdditionalCosts: 0m,
            MeasurementAmount: null,
            ExchangeRate: null,
            ExchangeRateDate: null,
            AccumulatedDepreciation: 0m,
            AccumulatedImpairment: 0m,
            ResidualValueBaseAmount: null,
            AvailableForUseDate: null,
            Notes: null));
        line.Succeeded.ShouldBeTrue($"{line.Code}: {string.Join(", ", line.Errors)}");

        var execute = await TestApp.SendAsync(new ExecuteRegistrationCommand(openingOperationId));
        execute.Succeeded.ShouldBeFalse();
        execute.Code.ShouldBe(ErrorCodes.Assets.RecognitionAlreadyExists);
    }

    [Test]
    public async Task Fully_depreciated_opening_balance_is_accepted_and_posts_the_gross_legs()
    {
        await RunAsPreparerAsync();

        var groupId = _assetGroupId;
        var asset = new Asset
        {
            Code = "AST-REG-OPEN-01",
            Name = "أصل افتتاحي مُهلك بالكامل",
            AssetGroupId = groupId,
            Status = AssetAssetStatus.Draft,
            IsActive = true
        };
        await TestApp.AddAsync(asset);

        var registered = await TestApp.SendAsync(new CreateRegistrationCommand(
            OperationDate: OperationDate,
            SourceType: AssetRegistrationSource.OpeningBalance,
            AccountingMode: AccountingMode.CreateEntry,
            CounterAccountId: _counterAccountId,
            DocumentNumber: null,
            Notes: "رصيد افتتاحي مُهلك بالكامل"));
        registered.Succeeded.ShouldBeTrue($"{registered.Code}: {string.Join(", ", registered.Errors)}");
        var operationId = registered.Value!;

        var line = await TestApp.SendAsync(new AddRegistrationLineCommand(
            AssetOperationId: operationId,
            AssetId: asset.Id,
            SourceAssetReceiptLineId: null,
            SourceCountLineId: null,
            AssetGroupId: null,
            AcquisitionType: AssetAcquisitionType.Inherited,
            AcquisitionDate: new DateOnly(2015, 1, 1),
            SourcePartyId: null,
            DocumentNumber: null,
            CurrencyId: _baseCurrencyId,
            PurchaseCost: 1000m,
            AdditionalCosts: 0m,
            MeasurementAmount: null,
            ExchangeRate: null,
            ExchangeRateDate: null,
            AccumulatedDepreciation: 1000m,
            AccumulatedImpairment: 0m,
            ResidualValueBaseAmount: null,
            AvailableForUseDate: new DateOnly(2015, 2, 1),
            Notes: null));
        line.Succeeded.ShouldBeTrue($"{line.Code}: {string.Join(", ", line.Errors)}");

        var submitted = await SubmitAndApproveAsync(operationId);
        var execute = await TestApp.SendAsync(new ExecuteRegistrationCommand(operationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        await WaitForLedgerCompletionAsync(operationId);

        var registrationLines = await TestApp.WhereAsync<AssetRegistrationLine>(
            l => l.AssetId == asset.Id);
        registrationLines[0].RecognizedCost.ShouldBe(1000m);

        var links = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.AssetOperationId == operationId
                && l.LinkPurpose == AssetJournalLinkPurpose.ProducedEntry);
        links.Count.ShouldBe(1);

        var entryLines = await TestApp.WhereAsync<JournalEntryLine>(
            l => l.JournalEntryId == links[0].JournalEntryId);
        entryLines.Sum(l => l.Debit).ShouldBe(entryLines.Sum(l => l.Credit));

        // Gross on the asset account; the whole recognising entry is the gross leg plus
        // the opening accumulator leg, and the counter account carries nothing because
        // the book value is zero.
        entryLines.Where(l => l.AccountId == _assetAccountId)
            .Sum(l => l.Debit).ShouldBe(1000m);
        entryLines.Where(l => l.AccountId == _accumulatedDepreciationAccountId)
            .Sum(l => l.Credit).ShouldBe(1000m);
        entryLines.Where(l => l.AccountId == _counterAccountId)
            .Sum(l => l.Credit).ShouldBe(0m);
    }

    [Test]
    public async Task Foreign_currency_line_freezes_its_rate_and_posts_base_amounts()
    {
        await RunAsPreparerAsync();

        var asset = new Asset
        {
            Code = "AST-REG-FX-01",
            Name = "أصل مُسجل بعملة أجنبية",
            AssetGroupId = _assetGroupId,
            Status = AssetAssetStatus.Draft,
            IsActive = true
        };
        await TestApp.AddAsync(asset);

        var registered = await TestApp.SendAsync(new CreateRegistrationCommand(
            OperationDate: OperationDate,
            SourceType: AssetRegistrationSource.Direct,
            AccountingMode: AccountingMode.CreateEntry,
            CounterAccountId: _counterAccountId,
            DocumentNumber: "قرار شراء مباشر 7/2025",
            Notes: "قياس بعملة أجنبية"));
        registered.Succeeded.ShouldBeTrue($"{registered.Code}: {string.Join(", ", registered.Errors)}");
        var operationId = registered.Value!;

        var line = await TestApp.SendAsync(new AddRegistrationLineCommand(
            AssetOperationId: operationId,
            AssetId: asset.Id,
            SourceAssetReceiptLineId: null,
            SourceCountLineId: null,
            AssetGroupId: null,
            AcquisitionType: AssetAcquisitionType.Purchase,
            AcquisitionDate: OperationDate,
            SourcePartyId: null,
            DocumentNumber: "فatura المورد 77",
            CurrencyId: _usaDollarCurrencyId,
            PurchaseCost: 100m,
            AdditionalCosts: 0m,
            MeasurementAmount: null,
            ExchangeRate: 2.5m,
            ExchangeRateDate: OperationDate,
            AccumulatedDepreciation: 0m,
            AccumulatedImpairment: 0m,
            ResidualValueBaseAmount: null,
            AvailableForUseDate: OperationDate,
            Notes: null));
        line.Succeeded.ShouldBeTrue($"{line.Code}: {string.Join(", ", line.Errors)}");

        await SubmitAndApproveAsync(operationId);
        var execute = await TestApp.SendAsync(new ExecuteRegistrationCommand(operationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        await WaitForLedgerCompletionAsync(operationId);

        // FR-047: the rate is frozen on the line and the recognised cost is in base currency.
        var registrationLines = await TestApp.WhereAsync<AssetRegistrationLine>(
            l => l.AssetId == asset.Id);
        registrationLines[0].ExchangeRate.ShouldBe(2.5m);
        registrationLines[0].ExchangeRateDate.ShouldBe(OperationDate);
        registrationLines[0].RecognizedCost.ShouldBe(250m);

        var links = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.AssetOperationId == operationId
                && l.LinkPurpose == AssetJournalLinkPurpose.ProducedEntry);
        links.Count.ShouldBe(1);

        var entryLines = await TestApp.WhereAsync<JournalEntryLine>(
            l => l.JournalEntryId == links[0].JournalEntryId);
        entryLines.Sum(l => l.Debit).ShouldBe(entryLines.Sum(l => l.Credit));
        entryLines.Where(l => l.AccountId == _assetAccountId)
            .Sum(l => l.Debit * l.ExchangeRate).ShouldBe(250m);
    }

    [Test]
    public async Task Count_source_registration_requires_a_completed_reviewed_count()
    {
        var (countOperationId, foundLineId) = await SeedCompletedCountAsync();

        await RunAsPreparerAsync();
        var registered = await TestApp.SendAsync(new CreateRegistrationCommand(
            OperationDate: OperationDate,
            SourceType: AssetRegistrationSource.Count,
            AccountingMode: AccountingMode.CreateEntry,
            CounterAccountId: _counterAccountId,
            DocumentNumber: null,
            Notes: "تسجيل موجود غير مسجَّل مكتشف بالجرد"));
        registered.Succeeded.ShouldBeTrue($"{registered.Code}: {string.Join(", ", registered.Errors)}");
        var operationId = registered.Value!;

        // FR-039b: the card for the unregistered found item is created by the
        // registration line itself, so no asset id is passed.
        var line = await TestApp.SendAsync(new AddRegistrationLineCommand(
            AssetOperationId: operationId,
            AssetId: null,
            SourceAssetReceiptLineId: null,
            SourceCountLineId: foundLineId,
            AssetGroupId: _assetGroupId,
            AcquisitionType: AssetAcquisitionType.Purchase,
            AcquisitionDate: null,
            SourcePartyId: null,
            DocumentNumber: null,
            CurrencyId: _baseCurrencyId,
            PurchaseCost: 300m,
            AdditionalCosts: 0m,
            MeasurementAmount: null,
            ExchangeRate: null,
            ExchangeRateDate: null,
            AccumulatedDepreciation: 0m,
            AccumulatedImpairment: 0m,
            ResidualValueBaseAmount: null,
            AvailableForUseDate: OperationDate,
            Notes: null));
        line.Succeeded.ShouldBeTrue($"{line.Code}: {string.Join(", ", line.Errors)}");

        await SubmitAndApproveAsync(operationId);
        var execute = await TestApp.SendAsync(new ExecuteRegistrationCommand(operationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        await WaitForLedgerCompletionAsync(operationId);

        var createdCards = await TestApp.WhereAsync<Asset>(
            a => a.Name == "خزانة غير مسجَّلة وجدت بالجرد");
        createdCards.Count.ShouldBe(1);
        createdCards[0].AssetGroupId.ShouldBe(_assetGroupId);
        // Asset-card lifecycle decision: the settled card starts Draft like every
        // other path; the registration's posting is what completes it to Active.
        createdCards[0].Status.ShouldBe(AssetAssetStatus.Draft);
    }

    [Test]
    public async Task Unreviewed_count_blocks_the_count_source()
    {
        var (countOperationId, foundLineId) = await SeedCompletedCountAsync(reviewed: false);

        await RunAsPreparerAsync();
        var registered = await TestApp.SendAsync(new CreateRegistrationCommand(
            OperationDate: OperationDate,
            SourceType: AssetRegistrationSource.Count,
            AccountingMode: AccountingMode.CreateEntry,
            CounterAccountId: _counterAccountId,
            DocumentNumber: null,
            Notes: "تسجيل قبل مراجعة الجرد"));
        registered.Succeeded.ShouldBeTrue($"{registered.Code}: {string.Join(", ", registered.Errors)}");
        var operationId = registered.Value!;

        var line = await TestApp.SendAsync(new AddRegistrationLineCommand(
            AssetOperationId: operationId,
            AssetId: null,
            SourceAssetReceiptLineId: null,
            SourceCountLineId: foundLineId,
            AssetGroupId: _assetGroupId,
            AcquisitionType: AssetAcquisitionType.Purchase,
            AcquisitionDate: null,
            SourcePartyId: null,
            DocumentNumber: null,
            CurrencyId: _baseCurrencyId,
            PurchaseCost: 300m,
            AdditionalCosts: 0m,
            MeasurementAmount: null,
            ExchangeRate: null,
            ExchangeRateDate: null,
            AccumulatedDepreciation: 0m,
            AccumulatedImpairment: 0m,
            ResidualValueBaseAmount: null,
            AvailableForUseDate: null,
            Notes: null));
        line.Succeeded.ShouldBeFalse();
        line.Code.ShouldBe(ErrorCodes.Assets.CountSourceNotReviewed);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>The receipt walk: direct acquisition → accepted line → one card.</summary>
    private async Task<(int OperationId, int ReceiptLineId, int AssetId)> ReceiveOneCardAsync()
    {
        var locationId = await AssetTestFixtures.CreateLocationAsync("LOC-REG-RCV");
        var employeeId = await AssetTestFixtures.CreateReceiverAsync("EMP-REG-01");

        var unitId = await AssetTestFixtures.CreateUnitAsync("UNT-REG");
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-REG-01", unitId, isStockManaged: false);

        await RunAsPreparerAsync();
        var (purchaseOrderId, purchaseOrderDetailId) =
            await AssetTestFixtures.CreatePurchaseOrderAsync(itemId, unitId, 1m);

        var created = await TestApp.SendAsync(new CreateReceiptCommand(
            OperationDate: OperationDate,
            SourceType: AssetReceiptSource.DirectAcquisition,
            LocationId: locationId,
            ReceivedByEmployeeId: employeeId,
            SourcePurchaseOrderId: purchaseOrderId,
            SourcePartyId: null,
            HandoverReference: "مذكرة استلام اختبار",
            Notes: "استلام مباشر لاختبار التسجيل"));
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        var receiptOperationId = created.Value!;

        var added = await TestApp.SendAsync(new AddReceiptLineCommand(
            AssetOperationId: receiptOperationId,
            SourceStockTransactionId: null,
            SourcePurchaseOrderDetailId: purchaseOrderDetailId,
            Description: "بناية استُلمت بشراء مباشر",
            SerialNumber: "SN-REG-01",
            Notes: null));
        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");

        var inspected = await TestApp.SendAsync(new RecordInspectionCommand(
            AssetReceiptLineId: added.Value!,
            IsAccepted: true,
            Condition: AssetCondition.Serviceable,
            RejectionReason: null,
            Notes: null));
        inspected.Succeeded.ShouldBeTrue($"{inspected.Code}: {string.Join(", ", inspected.Errors)}");

        var receiptOperation = await TestApp.FindAsync<AssetOperation>(receiptOperationId);
        receiptOperation.ShouldNotBeNull();
        await SubmitAsync(receiptOperationId, receiptOperation!.RowVersion);

        await RunAsApproverAsync();
        receiptOperation = await TestApp.FindAsync<AssetOperation>(receiptOperationId);
        receiptOperation.ShouldNotBeNull();
        await ApproveAsync(receiptOperationId, receiptOperation!.RowVersion);

        await RunAsPreparerAsync();
        var execute = await TestApp.SendAsync(new ExecuteReceiptCommand(receiptOperationId, _assetGroupId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        var receiptLine = await TestApp.FindAsync<AssetReceiptLine>(added.Value!);
        receiptLine.ShouldNotBeNull();
        receiptLine!.AssetId.ShouldNotBeNull();

        return (receiptOperationId, added.Value, receiptLine.AssetId!.Value);
    }

    private async Task<int> RegisterDirectlyAsync(int assetId, int currencyId, decimal cost, decimal? rate)
    {
        await RunAsPreparerAsync();
        var registered = await TestApp.SendAsync(new CreateRegistrationCommand(
            OperationDate: OperationDate,
            SourceType: AssetRegistrationSource.Direct,
            AccountingMode: AccountingMode.CreateEntry,
            CounterAccountId: _counterAccountId,
            DocumentNumber: "قرار تسجيل مباشر",
            Notes: null));
        registered.Succeeded.ShouldBeTrue($"{registered.Code}: {string.Join(", ", registered.Errors)}");
        var operationId = registered.Value!;

        var line = await TestApp.SendAsync(new AddRegistrationLineCommand(
            AssetOperationId: operationId,
            AssetId: assetId,
            SourceAssetReceiptLineId: null,
            SourceCountLineId: null,
            AssetGroupId: null,
            AcquisitionType: AssetAcquisitionType.Purchase,
            AcquisitionDate: OperationDate,
            SourcePartyId: null,
            DocumentNumber: null,
            CurrencyId: currencyId,
            PurchaseCost: cost,
            AdditionalCosts: 0m,
            MeasurementAmount: null,
            ExchangeRate: rate,
            ExchangeRateDate: rate is null ? null : OperationDate,
            AccumulatedDepreciation: 0m,
            AccumulatedImpairment: 0m,
            ResidualValueBaseAmount: null,
            AvailableForUseDate: OperationDate,
            Notes: null));
        line.Succeeded.ShouldBeTrue($"{line.Code}: {string.Join(", ", line.Errors)}");

        await SubmitAndApproveAsync(operationId);
        var execute = await TestApp.SendAsync(new ExecuteRegistrationCommand(operationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");
        await WaitForLedgerCompletionAsync(operationId);

        return operationId;
    }

    /// <summary>A comprehensive, completed count whose only line is an unregistered found item.</summary>
    private async Task<(int OperationId, int FoundLineId)> SeedCompletedCountAsync(bool reviewed = true)
    {
        var locationId = await AssetTestFixtures.CreateLocationAsync("LOC-REG-CNT");

        await RunAsPreparerAsync();
        var started = await TestApp.SendAsync(new StartCountCommand(
            OperationDate: OperationDate,
            CountType: AssetCountType.Comprehensive));
        started.Succeeded.ShouldBeTrue($"{started.Code}: {string.Join(", ", started.Errors)}");
        var countOperationId = started.Value!;

        var recorded = await TestApp.SendAsync(new RecordCountLineCommand(
            AssetOperationId: countOperationId,
            AssetId: null,
            UnregisteredDescription: "خزانة غير مسجَّلة وجدت بالجرد",
            ObservedSerialNumber: "SN-FOUND-01",
            PhysicalLocationId: locationId,
            PhysicalEmployeeId: null,
            PhysicalDepartmentId: null,
            PhysicalCondition: AssetCondition.Serviceable,
            FoundState: AssetCountFoundState.Found,
            DiscrepancyNotes: "موجود في الموقع وليس في النظام"));
        recorded.Succeeded.ShouldBeTrue($"{recorded.Code}: {string.Join(", ", recorded.Errors)}");

        var operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        await SubmitAsync(countOperationId, operation!.RowVersion);

        await RunAsCountReviewerAsync();
        operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        await ApproveAsync(countOperationId, operation!.RowVersion);

        if (reviewed)
        {
            var review = await TestApp.SendAsync(new ReviewCountCommand(
                AssetOperationId: countOperationId,
                RowVersion: (await TestApp.FindAsync<AssetOperation>(countOperationId))!.RowVersion));
            review.Succeeded.ShouldBeTrue($"{review.Code}: {string.Join(", ", review.Errors)}");
        }

        var complete = await TestApp.SendAsync(new CompleteCountCommand(
            AssetOperationId: countOperationId,
            RowVersion: (await TestApp.FindAsync<AssetOperation>(countOperationId))!.RowVersion));
        complete.Succeeded.ShouldBeTrue($"{complete.Code}: {string.Join(", ", complete.Errors)}");

        var lines = await TestApp.WhereAsync<AssetCountLine>(
            l => l.AssetOperationId == countOperationId);
        return (countOperationId, lines.Single(l => l.AssetId is null).Id);
    }

    private async Task<int> SubmitAndApproveAsync(int operationId)
    {
        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        await SubmitAsync(operationId, operation!.RowVersion);

        await RunAsApproverAsync();
        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        await ApproveAsync(operationId, operation!.RowVersion);

        await RunAsPreparerAsync();
        return operationId;
    }

    private static async Task SubmitAsync(int operationId, byte[] rowVersion)
    {
        var submit = await TestApp.SendAsync(new SubmitOperationCommand(operationId, rowVersion));
        submit.Succeeded.ShouldBeTrue($"{submit.Code}: {string.Join(", ", submit.Errors)}");
    }

    private static async Task ApproveAsync(int operationId, byte[] rowVersion)
    {
        var approve = await TestApp.SendAsync(new ApproveOperationCommand(
            operationId, rowVersion, Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue($"{approve.Code}: {string.Join(", ", approve.Errors)}");
    }

    private static async Task WaitForLedgerCompletionAsync(int operationId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        AssetOperation? operation = null;
        while (DateTime.UtcNow < deadline)
        {
            operation = await TestApp.FindAsync<AssetOperation>(operationId);
            if (operation!.Status == AssetOperationStatus.Completed)
                return;
            await Task.Delay(250);
        }

        var messages = await TestApp.WhereAsync<OutboxMessage>(m =>
            m.AggregateId == operationId.ToString()
            && m.TypeName.Contains("AssetOperationPostingRequested", StringComparison.Ordinal));
        operation!.Status.ShouldBe(AssetOperationStatus.Completed,
            $"لم يؤكد دفتر الأستاذ العملية {operationId}; الرسالة: "
            + string.Join("; ", messages.Select(m => $"{m.Status} {m.ErrorMessage}")));
    }

    private static async Task<int> SeedCurrencyAsync(string code, bool isBase)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var currency = new Currency
        {
            Code = code,
            Name = isBase ? "ريال سعودي" : "دولار أمريكي",
            Symbol = isBase ? "ر.س" : "$",
            IsBase = isBase,
            IsActive = true
        };
        context.Currencies.Add(currency);
        await context.SaveChangesAsync();
        return currency.Id;
    }

    private static async Task SeedOpenYearWithPeriodsAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var year = new FiscalYear
        {
            Name = "سنة اختبار التسجيل",
            YearNumber = 2025,
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 12, 31),
            Status = FiscalYearStatus.Open,
            IsActive = true
        };
        context.FiscalYears.Add(year);
        await context.SaveChangesAsync();

        context.FiscalPeriods.Add(new FiscalPeriod
        {
            FiscalYearId = year.Id,
            PeriodNumber = 1,
            Name = "يناير 2025",
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 1, 31),
            IsActive = true
        });
        await context.SaveChangesAsync();
    }

    private static async Task<(int AssetAccountId, int CounterAccountId, int AccumulatedDepreciationAccountId,
        int AccumulatedImpairmentAccountId)> SeedLedgerAccountsAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var assetAccountGroup = new AccountGroup
        {
            Code = "AG-REG-ASSET",
            Name = "حسابات الموجود — اختبار التسجيل",
            Type = AccountGroupType.Asset,
            NormalBalance = NormalBalanceType.Debit,
            IsActive = true
        };
        var counterAccountGroup = new AccountGroup
        {
            Code = "AG-REG-COUNTER",
            Name = "حسابات المقابل — اختبار التسجيل",
            Type = AccountGroupType.Liability,
            NormalBalance = NormalBalanceType.Credit,
            IsActive = true
        };
        context.AccountGroups.AddRange(assetAccountGroup, counterAccountGroup);
        await context.SaveChangesAsync();

        static Account MakeAccount(int accountGroupId, string code, string name) => new()
        {
            Code = code,
            Name = name,
            AccountGroupId = accountGroupId,
            NormalBalance = NormalBalanceType.Debit,
            IsPostable = true,
            IsActive = true
        };

        var assetAccount = MakeAccount(assetAccountGroup.Id, "1601-REG", "الأصول الثابتة — اختبار التسجيل");
        var accumulatedDepreciation = MakeAccount(assetAccountGroup.Id, "1602-REG", "مجمع الإهلاك — اختبار التسجيل");
        var accumulatedImpairment = MakeAccount(assetAccountGroup.Id, "1603-REG", "مجمع الانخفاض — اختبار التسجيل");
        var counterAccount = MakeAccount(counterAccountGroup.Id, "1101-REG", "حساب التمويل المقابل — اختبار التسجيل");
        context.Accounts.AddRange(assetAccount, accumulatedDepreciation, accumulatedImpairment, counterAccount);
        await context.SaveChangesAsync();

        return (assetAccount.Id, counterAccount.Id, accumulatedDepreciation.Id, accumulatedImpairment.Id);
    }

    private async Task<int> SeedGroupAsync(
        int assetAccountId,
        int accumulatedDepreciationAccountId,
        int accumulatedImpairmentAccountId)
    {
        var group = new AssetGroup
        {
            Code = "AG-REG-01",
            Name = "مجموعة أصول اختبار التسجيل",
            AssetCategory = "مباني",
            IsActive = true,
            IsDepreciable = true,
            DepreciationMethod = AssetDepreciationMethod.StraightLine,
            DefaultUsefulLifeYears = 10,
            ResidualValuePercentage = 5m,
            AssetAccountId = assetAccountId,
            AccumulatedDepreciationAccountId = accumulatedDepreciationAccountId,
            AccumulatedImpairmentAccountId = accumulatedImpairmentAccountId,
            DisposalAccountId = _counterAccountId
        };
        await TestApp.AddAsync(group);
        return group.Id;
    }

    private static async Task EnsureJournalEntrySequenceAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sequence = await context.DocumentSequences
            .FirstOrDefaultAsync(s => s.DocumentType == "JournalEntry");
        if (sequence is null)
        {
            context.DocumentSequences.Add(new DocumentSequence
            {
                Name = "تسلسل القيود المحاسبية",
                DocumentType = "JournalEntry",
                CurrentNumber = 0,
                IsActive = true
            });
        }
        else
        {
            sequence.CurrentNumber = 0;
        }

        await context.SaveChangesAsync();
    }

    private static Task RunAsPreparerAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            PreparerLogin,
            PermissionCodes.AssetRegistrationsPrepare,
            PermissionCodes.AssetRegistrationsSubmit,
            PermissionCodes.AssetRegistrationsExecute,
            PermissionCodes.AssetReceiptsPrepare,
            PermissionCodes.AssetReceiptsSubmit,
            PermissionCodes.AssetReceiptsExecute,
            PermissionCodes.AssetReceiptsInspect,
            PermissionCodes.AssetCountsPrepare,
            PermissionCodes.AssetCountsSubmit);

    private static Task RunAsApproverAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            ApproverLogin,
            PermissionCodes.AssetRegistrationsApprove,
            PermissionCodes.AssetReceiptsApprove);

    private static Task RunAsCountReviewerAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            ApproverLogin,
            PermissionCodes.AssetCountsApprove,
            PermissionCodes.AssetCountsReview);
}
