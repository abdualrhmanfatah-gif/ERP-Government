using System.Collections.Concurrent;
using ERP_Government.Application.Assets.JournalLinks.Commands.AllocateExistingEntryLine;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP_Government.Application.FunctionalTests.Assets.JournalLinks;

/// <summary>
/// T149 / FR-093…FR-096: an existing, already posted journal line is drawn onto a
/// registration line — the row carries the four allocation fields only, respects
/// the frozen base amount of the line it draws on, and a second request that
/// passes the headroom either at check time or at concurrency time is refused.
/// </summary>
[TestFixture]
public class AllocationTests : TestBase
{
    private const string ApproverLogin = "assets.alloc.approver@local";

    private static readonly DateOnly JanuaryTo = new(2025, 1, 15);

    private int _baseCurrencyId;
    private int _assetGroupId;
    private int _assetAccountId;
    private int _accumulatedDepreciationAccountId;
    private int _assetId;
    private int _registrationLineId;
    private int _registrationOperationId;
    private long _grossLineId;
    private long _depreciationLineId;

    private sealed record LedgerAccounts(
        int AssetAccountId,
        int AccumulatedDepreciationAccountId,
        int AccumulatedImpairmentAccountId);

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();
        AssetTestFixtures.ResetPreparedUsers();

        await RunAsUserAsync(ApproverLogin, PermissionCodes.AssetRegistrationsApprove);

        _baseCurrencyId = await SeedCurrencyAsync();
        var (fiscalYearId, periodId) = await SeedYearAndPeriodAsync();
        var ledgerAccounts = await SeedLedgerAccountsAsync();
        _assetAccountId = ledgerAccounts.AssetAccountId;
        _accumulatedDepreciationAccountId = ledgerAccounts.AccumulatedDepreciationAccountId;
        var accumulatedImpairmentAccountId = ledgerAccounts.AccumulatedImpairmentAccountId;

        _assetGroupId = await SeedGroupAsync(accumulatedImpairmentAccountId);
        _assetId = await SeedAssetAsync();
        (_registrationOperationId, _registrationLineId) =
            await SeedRegistrationAsync(periodId);

        (_grossLineId, _depreciationLineId) = await SeedPostedEntryAsync(fiscalYearId, periodId);
    }

    [Test]
    public async Task One_allocation_carries_exactly_the_four_fields_and_binds_to_the_line_operation()
    {
        var allocated = await TestApp.SendAsync(new AllocateExistingEntryLineCommand(
            JournalEntryLineId: _grossLineId,
            AssetRegistrationLineId: _registrationLineId,
            AllocationRole: AssetAllocationRole.AssetGross,
            AllocatedBaseAmount: 60m));
        allocated.Succeeded.ShouldBeTrue($"{allocated.Code}: {string.Join(", ", allocated.Errors)}");

        var link = (await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.JournalEntryLineId == _grossLineId)).Single();
        link.AssetOperationId.ShouldBe(_registrationOperationId);
        link.JournalEntryId.ShouldBeGreaterThan(0);
        link.LinkPurpose.ShouldBe(AssetJournalLinkPurpose.Allocation);
        link.JournalEntryType.ShouldBe(AssetJournalEntryType.Recognition);
        link.AssetRegistrationLineId.ShouldBe(_registrationLineId);
        link.AllocationRole.ShouldBe(AssetAllocationRole.AssetGross);
        link.AllocatedBaseAmount.ShouldBe(60m);
    }

    [Test]
    public async Task Allocations_stay_within_the_frozen_base_amount_of_the_line()
    {
        // FR-094: the first share takes the bulk, the second stops below the frozen 100.
        var first = await TestApp.SendAsync(new AllocateExistingEntryLineCommand(
            JournalEntryLineId: _grossLineId,
            AssetRegistrationLineId: _registrationLineId,
            AllocationRole: AssetAllocationRole.AssetGross,
            AllocatedBaseAmount: 60m));
        first.Succeeded.ShouldBeTrue($"{first.Code}: {string.Join(", ", first.Errors)}");

        var overflowing = await TestApp.SendAsync(new AllocateExistingEntryLineCommand(
            JournalEntryLineId: _grossLineId,
            AssetRegistrationLineId: _registrationLineId,
            AllocationRole: AssetAllocationRole.AssetGross,
            AllocatedBaseAmount: 50m));
        overflowing.Succeeded.ShouldBeFalse();
        overflowing.Code.ShouldBe(ErrorCodes.Assets.AllocationExceedsAvailableAmount);

        var excessRows = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.JournalEntryLineId == _grossLineId && l.AllocatedBaseAmount > 60m);
        excessRows.ShouldBeEmpty();

        // A second line of the same entry serves another role at its own amount.
        var accumulated = await TestApp.SendAsync(new AllocateExistingEntryLineCommand(
            JournalEntryLineId: _depreciationLineId,
            AssetRegistrationLineId: _registrationLineId,
            AllocationRole: AssetAllocationRole.AccumulatedDepreciation,
            AllocatedBaseAmount: 40m));
        accumulated.Succeeded.ShouldBeTrue($"{accumulated.Code}: {string.Join(", ", accumulated.Errors)}");

        var accumulatedLink = (await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.JournalEntryLineId == _depreciationLineId)).Single();
        accumulatedLink.AllocationRole.ShouldBe(AssetAllocationRole.AccumulatedDepreciation);
        accumulatedLink.AllocatedBaseAmount.ShouldBe(40m);
    }

    [Test]
    public async Task The_allocation_role_demands_its_own_account_and_side()
    {
        var mismatched = await TestApp.SendAsync(new AllocateExistingEntryLineCommand(
            JournalEntryLineId: _grossLineId,
            AssetRegistrationLineId: _registrationLineId,
            AllocationRole: AssetAllocationRole.AccumulatedDepreciation,
            AllocatedBaseAmount: 10m));
        mismatched.Succeeded.ShouldBeFalse();
        mismatched.Code.ShouldBe(ErrorCodes.Assets.AllocationRoleMismatch);

        var links = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.JournalEntryLineId == _grossLineId);
        links.ShouldBeEmpty();
    }

    [Test]
    public async Task Two_allocations_race_for_one_line_and_one_loses()
    {
        var outcomes = new ConcurrentBag<Result<int>>();
        await Task.WhenAll(
            Task.Run(async () => outcomes.Add(await TestApp.SendAsync(
                new AllocateExistingEntryLineCommand(
                    JournalEntryLineId: _grossLineId,
                    AssetRegistrationLineId: _registrationLineId,
                    AllocationRole: AssetAllocationRole.AssetGross,
                    AllocatedBaseAmount: 60m)))),
            Task.Run(async () => outcomes.Add(await TestApp.SendAsync(
                new AllocateExistingEntryLineCommand(
                    JournalEntryLineId: _grossLineId,
                    AssetRegistrationLineId: _registrationLineId,
                    AllocationRole: AssetAllocationRole.AssetGross,
                    AllocatedBaseAmount: 60m)))));

        outcomes.Count.ShouldBe(2);
        outcomes.Count(o => o.Succeeded).ShouldBe(1, "سطر القيد الواحد لا يتحمّل تخصيصين متزامنين");

        var linkRows = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.JournalEntryLineId == _grossLineId);
        linkRows.Count.ShouldBe(1);
        linkRows.Sum(l => l.AllocatedBaseAmount).ShouldBe(60m);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static async Task<int> SeedCurrencyAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var currency = new Currency
        {
            Code = "SAR",
            Name = "ريال سعودي",
            Symbol = "ر.س",
            IsBase = true,
            IsActive = true
        };
        context.Currencies.Add(currency);
        await context.SaveChangesAsync();
        return currency.Id;
    }

    private static async Task<(int FiscalYearId, int PeriodId)> SeedYearAndPeriodAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var year = new FiscalYear
        {
            Name = "سنة اختبار التخصيص",
            YearNumber = 2025,
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 12, 31),
            Status = FiscalYearStatus.Open,
            IsActive = true
        };
        context.FiscalYears.Add(year);
        await context.SaveChangesAsync();

        var period = new FiscalPeriod
        {
            FiscalYearId = year.Id,
            PeriodNumber = 1,
            Name = "يناير 2025",
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 1, 31),
            IsActive = true
        };
        context.FiscalPeriods.Add(period);
        await context.SaveChangesAsync();

        return (year.Id, period.Id);
    }

    private static async Task<LedgerAccounts> SeedLedgerAccountsAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var assetAccountGroup = new AccountGroup
        {
            Code = "AG-ALLOC-ASSET",
            Name = "حسابات الأصول — اختبار التخصيص",
            Type = AccountGroupType.Asset,
            NormalBalance = NormalBalanceType.Debit,
            IsActive = true
        };
        context.AccountGroups.Add(assetAccountGroup);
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

        var assetAccount = MakeAccount(assetAccountGroup.Id, "1601-ALLOC", "الأصول الثابتة — اختبار التخصيص");
        var accumulatedDepreciation =
            MakeAccount(assetAccountGroup.Id, "1602-ALLOC", "مجمع الإهلاك — اختبار التخصيص");
        var accumulatedImpairment =
            MakeAccount(assetAccountGroup.Id, "1603-ALLOC", "مجمع الانخفاض — اختبار التخصيص");
        context.Accounts.AddRange(assetAccount, accumulatedDepreciation, accumulatedImpairment);
        await context.SaveChangesAsync();

        return new LedgerAccounts(
            assetAccount.Id, accumulatedDepreciation.Id, accumulatedImpairment.Id);
    }

    private async Task<int> SeedGroupAsync(int accumulatedImpairmentAccountId)
    {
        var group = new AssetGroup
        {
            Code = "AG-ALLOC-01",
            Name = "مجموعة أصول اختبار التخصيص",
            AssetCategory = "معدات",
            IsActive = true,
            IsDepreciable = true,
            DepreciationMethod = AssetDepreciationMethod.StraightLine,
            DefaultUsefulLifeYears = 5,
            ResidualValuePercentage = 10m,
            AssetAccountId = _assetAccountId,
            AccumulatedDepreciationAccountId = _accumulatedDepreciationAccountId,
            AccumulatedImpairmentAccountId = accumulatedImpairmentAccountId
        };
        await TestApp.AddAsync(group);
        return group.Id;
    }

    private async Task<int> SeedAssetAsync()
    {
        var asset = new Asset
        {
            Code = "AST-ALLOC-001",
            Name = "أصل اختبار التخصيص",
            AssetGroupId = _assetGroupId,
            Status = AssetAssetStatus.Active,
            IsActive = true,
            Condition = AssetCondition.Serviceable
        };
        await TestApp.AddAsync(asset);
        return asset.Id;
    }

    /// <summary>A completed registration whose line carries the recognized cost (FR-044).</summary>
    private async Task<(int OperationId, int LineId)> SeedRegistrationAsync(int periodId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var period = await context.FiscalPeriods.FirstAsync(p => p.Id == periodId);

        var operation = new AssetOperation
        {
            OperationNumber = "ASOP-ALLOC-REG-01",
            OperationType = AssetOperationType.Registration,
            OperationDate = JanuaryTo,
            Status = AssetOperationStatus.Completed,
            FiscalPeriodId = period.Id,
            ExecutedById = TestApp.GetUserId(),
            ExecutedAt = DateTimeOffset.UtcNow
        };
        await TestApp.AddAsync(operation);

        var registration = new AssetRegistration
        {
            AssetOperationId = operation.Id,
            SourceType = AssetRegistrationSource.Direct,
            AccountingMode = AccountingMode.CreateEntry,
            CounterAccountId = null,
            DocumentNumber = "قرار تخصيص قيد 9/2025"
        };
        await TestApp.AddAsync(registration);

        var line = new AssetRegistrationLine
        {
            AssetOperationId = operation.Id,
            LineNumber = 1,
            AssetId = _assetId,
            SourceAssetReceiptLineId = null,
            SourceCountLineId = null,
            AcquisitionType = AssetAcquisitionType.Purchase,
            AcquisitionDate = JanuaryTo,
            SourcePartyId = null,
            DocumentNumber = null,
            CurrencyId = _baseCurrencyId,
            PurchaseCost = 250m,
            AdditionalCosts = 0m,
            MeasurementAmount = null,
            ExchangeRate = 1m,
            ExchangeRateDate = null,
            BaseCurrencyId = _baseCurrencyId,
            AccumulatedDepreciation = 0m,
            AccumulatedImpairment = 0m,
            ResidualValueBaseAmount = null,
            AvailableForUseDate = JanuaryTo,
            Notes = null,
            RecognizedCost = 250m
        };
        await TestApp.AddAsync(line);

        return (operation.Id, line.Id);
    }

    /// <summary>A posted entry whose PostingSnapshot freezes BaseAmount 100 on the gross line.</summary>
    private async Task<(long GrossLineId, long DepreciationLineId)> SeedPostedEntryAsync(
        int fiscalYearId, int periodId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var entry = new JournalEntry
        {
            EntryNumber = "JE-ALLOC-01",
            DocumentDate = JanuaryTo,
            PostingDate = JanuaryTo,
            EntryStatus = EntryStatus.Posted,
            PeriodId = periodId,
            FiscalYearId = fiscalYearId,
            Narration = "قيد قائم مسبقًا للتخصيص",
            IsSystemGenerated = false
        };

        entry.Lines.Add(new JournalEntryLine
        {
            Sequence = 1,
            AccountId = _assetAccountId,
            CurrencyId = _baseCurrencyId,
            ExchangeRate = 1m,
            Debit = 100m,
            Credit = 0m
        });
        entry.Lines.Add(new JournalEntryLine
        {
            Sequence = 2,
            AccountId = _accumulatedDepreciationAccountId,
            CurrencyId = _baseCurrencyId,
            ExchangeRate = 1m,
            Debit = 0m,
            Credit = 40m
        });

        context.JournalEntries.Add(entry);
        await context.SaveChangesAsync();

        var grossLine = entry.Lines.OrderBy(l => l.Sequence).First();
        var accumulatedLine = entry.Lines.OrderBy(l => l.Sequence).Last();

        entry.PostingSnapshot = new PostingSnapshot
        {
            SchemaVersion = 1,
            BaseCurrencyId = _baseCurrencyId,
            EffectiveDate = JanuaryTo,
            Lines =
            [
                new PostingSnapshotLine
                {
                    JournalEntryLineId = grossLine.Id,
                    CurrencyId = _baseCurrencyId,
                    OriginalAmount = 100m,
                    BaseCurrencyId = _baseCurrencyId,
                    ExchangeRate = 1m,
                    ExchangeRateDate = JanuaryTo,
                    BaseAmount = 100m
                },
                new PostingSnapshotLine
                {
                    JournalEntryLineId = accumulatedLine.Id,
                    CurrencyId = _baseCurrencyId,
                    OriginalAmount = 40m,
                    BaseCurrencyId = _baseCurrencyId,
                    ExchangeRate = 1m,
                    ExchangeRateDate = JanuaryTo,
                    BaseAmount = 40m
                }
            ]
        };
        await context.SaveChangesAsync();

        return (grossLine.Id, accumulatedLine.Id);
    }

    private static Task RunAsUserAsync(string login, params string[] permissions) =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(login, permissions);
}
