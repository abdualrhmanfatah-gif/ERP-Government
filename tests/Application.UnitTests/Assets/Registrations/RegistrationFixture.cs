using ERP_Government.Application.Accounting.Common.Interfaces;
using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;
using ERP_Government.Application.Assets.Registrations.Commands.CreateRegistration;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Registrations;

/// <summary>
/// The registration suite's own in-memory world (US2): a base currency, a group wired
/// with the accounts a recognition entry needs, a counter account, a fiscal period and
/// a rate resolver the test controls. It owns its <see cref="ApplicationDbContext"/>
/// rather than reusing <see cref="AssetOperationTestData"/> because
/// <see cref="AddRegistrationLineCommandHandler"/> opens a transaction, which the
/// in-memory provider refuses unless the warning is ignored.
/// </summary>
internal sealed class RegistrationFixture : IDisposable
{
    public static readonly DateOnly OperationDate = new(2026, 1, 15);

    public RegistrationFixture()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"asset-registrations-{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(new RowVersionSimulator())
            .Options;

        Context = new ApplicationDbContext(options);
        User = AssetOperationTestData.User(7);

        var sequence = 0;
        Sequence = new Mock<IDocumentSequenceService>();
        Sequence
            .Setup(s => s.GenerateNextNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult($"ASOP-{Interlocked.Increment(ref sequence):D6}"));

        Rates = new Mock<IExchangeRateResolver>();
        Rates
            .Setup(r => r.GetEffectiveRateAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateOnly>(),
                It.IsAny<ExchangeRateType>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EffectiveRate?)null);

        Context.Currencies.AddRange(
            new Currency { Code = "SAR", Name = "ريال سعودي", IsBase = true, IsActive = true },
            new Currency { Code = "USD", Name = "دولار أمريكي", IsBase = false, IsActive = true });

        Context.FiscalPeriods.Add(new FiscalPeriod
        {
            FiscalYearId = 1,
            PeriodNumber = 1,
            Name = "2026-01",
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31)
        });

        PhysicalLocation = new Location { Code = "LOC-001", Name = "المستودع" };
        Context.Locations.Add(PhysicalLocation);

        var assetAccount = new Account { Code = "1600", Name = "الأصول الثابتة", IsPostable = true };
        var accumulatedDepreciation = new Account { Code = "1610", Name = "مجمع الإهلاك", IsPostable = true };
        var accumulatedImpairment = new Account { Code = "1620", Name = "مجمع الانخفاض", IsPostable = true };
        CounterAccount = new Account { Code = "1100", Name = "الصندوق", IsPostable = true };
        Context.Accounts.AddRange(
            assetAccount, accumulatedDepreciation, accumulatedImpairment, CounterAccount);

        Group = new AssetGroup
        {
            Code = "GRP-001",
            Name = "معدات مكتبية",
            AssetCategory = "أجهزة",
            IsActive = true
        };
        Context.AssetGroups.Add(Group);
        Context.SaveChanges();

        Group.AssetAccountId = assetAccount.Id;
        Group.AccumulatedDepreciationAccountId = accumulatedDepreciation.Id;
        Group.AccumulatedImpairmentAccountId = accumulatedImpairment.Id;
        Context.SaveChanges();

        Asset = new Asset
        {
            Code = "AST-000001",
            Name = "حاسب آلي مكتبي",
            AssetGroup = Group,
            Status = AssetAssetStatus.Active,
            IsActive = true
        };
        Context.Assets.Add(Asset);
        Context.SaveChanges();

        CreateHandler = new CreateRegistrationCommandHandler(Context, Sequence.Object);
        AddLineHandler = new AddRegistrationLineCommandHandler(Context, Sequence.Object);
        ExecuteHandler = new ExecuteRegistrationCommandHandler(Context, User, Rates.Object);
    }

    public ApplicationDbContext Context { get; }

    public IUser User { get; }

    public Mock<IDocumentSequenceService> Sequence { get; }

    public Mock<IExchangeRateResolver> Rates { get; }

    public AssetGroup Group { get; }

    public Asset Asset { get; }

    public Account CounterAccount { get; }

    public Location PhysicalLocation { get; }

    public CreateRegistrationCommandHandler CreateHandler { get; }

    public AddRegistrationLineCommandHandler AddLineHandler { get; }

    public ExecuteRegistrationCommandHandler ExecuteHandler { get; }

    public int BaseCurrencyId =>
        Context.Currencies.First(c => c.IsBase && c.IsActive).Id;

    public int ForeignCurrencyId =>
        Context.Currencies.First(c => !c.IsBase && c.IsActive).Id;

    public async Task<int> CreateAsync(
        AssetRegistrationSource sourceType = AssetRegistrationSource.Direct,
        AccountingMode accountingMode = AccountingMode.CreateEntry,
        int? counterAccountId = null,
        string? documentNumber = null)
    {
        var result = await CreateHandler.Handle(
            new CreateRegistrationCommand(
                OperationDate,
                sourceType,
                accountingMode,
                accountingMode == AccountingMode.CreateEntry
                    ? counterAccountId ?? CounterAccount.Id
                    : counterAccountId,
                documentNumber ?? (sourceType == AssetRegistrationSource.Direct ? "DOC-1" : null),
                null),
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);
        return result.Value;
    }

    public async Task<int> AddLineAsync(
        int assetOperationId,
        int? assetId = null,
        int? sourceCountLineId = null,
        decimal? purchaseCost = 1000m,
        decimal additionalCosts = 0m,
        decimal? measurementAmount = null,
        int? currencyId = null,
        decimal? exchangeRate = null,
        decimal accumulatedDepreciation = 0m,
        decimal accumulatedImpairment = 0m,
        int? assetGroupId = null)
    {
        var result = await AddLineHandler.Handle(
            new AddRegistrationLineCommand(
                assetOperationId,
                assetId,
                SourceAssetReceiptLineId: null,
                sourceCountLineId,
                assetGroupId,
                AssetAcquisitionType.Purchase,
                OperationDate,
                SourcePartyId: null,
                DocumentNumber: null,
                currencyId ?? BaseCurrencyId,
                purchaseCost,
                additionalCosts,
                measurementAmount,
                exchangeRate,
                ExchangeRateDate: null,
                accumulatedDepreciation,
                accumulatedImpairment,
                ResidualValueBaseAmount: null,
                AvailableForUseDate: null,
                Notes: null),
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);
        return result.Value;
    }

    /// <summary>
    /// Seeds the receipt-side machinery (US1) the direct path needs: one item with a
    /// carton unit holding a 12-to-1 conversion (R28's fixture), and one accepted
    /// receipt line drawn from a stock movement costing 120 per carton. The card the
    /// registration binds to then derives 10 per base unit from the movement.
    /// </summary>
    public async Task<int> SeedReceiptLineAsync()
    {
        var unit = new Unit { Code = "UNIT-CARTON", Name = "كرتون", ConversionToBase = 12m };
        var item = new Item
        {
            Code = "ITM-REG-1",
            Name = "مواد مكتبية",
            UnitId = unit.Id,
            ItemType = "Physical"
        };
        Context.AddRange(unit, item);
        await Context.SaveChangesAsync(CancellationToken.None);

        var receiptOperation = new AssetOperation
        {
            OperationNumber = "ASOP-REC-000001",
            OperationType = AssetOperationType.Receipt,
            OperationDate = OperationDate,
            Status = AssetOperationStatus.Completed
        };
        Context.AssetOperations.Add(receiptOperation);
        await Context.SaveChangesAsync(CancellationToken.None);

        var stockTransaction = new StockTransaction
        {
            TransactionNumber = "ST-000001",
            TransactionType = "AssetDirectedIssue",
            TransactionDate = OperationDate.ToDateTime(TimeOnly.MinValue),
            ReferenceType = ReceiptSourceTypes.AssetDirectedReferenceType,
            WarehouseId = 1,
            LocationId = 1,
            ItemId = item.Id,
            UnitId = unit.Id,
            Quantity = 1m,
            UnitCost = 120m
        };
        Context.StockTransactions.Add(stockTransaction);
        Context.AssetReceipts.Add(new AssetReceipt
        {
            AssetOperationId = receiptOperation.Id,
            SourceType = AssetReceiptSource.InventoryIssue,
            LocationId = 1,
            ReceivedByEmployeeId = 1
        });
        await Context.SaveChangesAsync(CancellationToken.None);

        var receiptId = Context.AssetReceipts.Single(r => r.AssetOperationId == receiptOperation.Id).Id;
        var receiptLine = new AssetReceiptLine
        {
            AssetOperationId = receiptOperation.Id,
            LineNumber = 1,
            SourceStockTransactionId = stockTransaction.Id,
            Description = "وحدة مستلمة",
            InspectionStatus = AssetInspectionStatus.Accepted,
            AssetId = Asset.Id // the receipt executed: its unit is bound to a card
        };
        Context.AssetReceiptLines.Add(receiptLine);
        await Context.SaveChangesAsync(CancellationToken.None);

        return receiptLine.Id;
    }

    /// <summary>Moves the document to the only state <c>ExecuteRegistration</c> accepts.</summary>
    public async Task ApproveAsync(int assetOperationId)
    {
        var operation = Context.AssetOperations.Single(o => o.Id == assetOperationId);
        operation.Status = AssetOperationStatus.Approved;
        operation.ApprovedById = 9;
        operation.ApprovedAt = DateTimeOffset.UtcNow;
        await Context.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// Seeds a count document (FR-039d's subject) with one unregistered-found line and
    /// one line that names <paramref name="countedAsset"/>.
    /// </summary>
    public async Task<(AssetOperation Operation, AssetCount Count, AssetCountLine Unregistered, AssetCountLine Registered)>
        SeedCountAsync(bool completed = true, bool reviewed = true, Asset? countedAsset = null)
    {
        var operation = new AssetOperation
        {
            OperationNumber = $"ASOP-C{Context.AssetOperations.Count() + 1:D4}",
            OperationType = AssetOperationType.Count,
            OperationDate = OperationDate,
            Status = completed ? AssetOperationStatus.Completed : AssetOperationStatus.Draft
        };
        Context.AssetOperations.Add(operation);

        var count = new AssetCount
        {
            AssetOperation = operation,
            CountType = AssetCountType.Partial,
            ResolvedScopeLabel = "الموقع: المستودع",
            SnapshotAt = DateTimeOffset.UtcNow,
            StartedAt = DateTimeOffset.UtcNow,
            CompletedAt = completed ? DateTimeOffset.UtcNow : null,
            ReviewedById = reviewed ? 7 : null,
            ReviewedAt = reviewed ? DateTimeOffset.UtcNow : null
        };
        Context.AssetCounts.Add(count);

        var unregistered = new AssetCountLine
        {
            AssetCount = count,
            LineNumber = 1,
            UnregisteredDescription = "طابعة لم تُسجَّل",
            PhysicalLocationId = PhysicalLocation.Id,
            PhysicalCondition = AssetCondition.Serviceable,
            FoundState = AssetCountFoundState.Found,
            CountedById = 7,
            CountedAt = DateTimeOffset.UtcNow
        };
        var registered = new AssetCountLine
        {
            AssetCount = count,
            LineNumber = 2,
            AssetId = (countedAsset ?? Asset).Id,
            FoundState = AssetCountFoundState.Found,
            CountedById = 7,
            CountedAt = DateTimeOffset.UtcNow
        };
        Context.AssetCountLines.AddRange(unregistered, registered);

        await Context.SaveChangesAsync(CancellationToken.None);
        return (operation, count, unregistered, registered);
    }

    public void Dispose() => Context.Dispose();
}
