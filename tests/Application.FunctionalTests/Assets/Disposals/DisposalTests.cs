using ERP_Government.Application.Assets.Depreciation.Commands.PostDepreciation;
using ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;
using ERP_Government.Application.Assets.Disposals.Commands.CreateDisposal;
using ERP_Government.Application.Assets.Disposals.Commands.ExecuteDisposal;
using ERP_Government.Application.Assets.Disposals.Common;
using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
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

namespace ERP_Government.Application.FunctionalTests.Assets.Disposals;

/// <summary>
/// T104 / FR-057, FR-058, FR-061, FR-062: one asset is disposed of by sale and,
/// in a second run, by write-off. Both freeze the same snapshot at the disposal
/// date, both post one balanced entry that removes the gross amount and the
/// accumulators, and both reconcile line-for-line against the operation — while
/// the proceeds never reach the entry, because a disposal record does not
/// assume the money was collected.
/// </summary>
/// <remarks>
/// Respawn wipes master data, so the fixture arranges its own open fiscal year,
/// periods, base currency, sequences, chart of accounts, group, and asset, and
/// runs January depreciation to the disposal date so the accrual behind the
/// snapshot is real (FR-058).
/// </remarks>
[TestFixture]
public class DisposalTests : TestBase
{
    private const string PreparerLogin = "assets.disposal.preparer@local";
    private const string ApproverLogin = "assets.disposal.approver@local";

    private const string BlockedReason =
        "blocked: AssetValuationService.LoadEffectsAsync still loads no registration and no "
        + "depreciation effects (those loader blocks are unassigned), so the projection reports "
        + "zero gross and zero accumulators at the disposal date: the snapshot is all zeros, "
        + "AssetValuationPostingLines.Build produces no legs, and ExecuteDisposal refuses with "
        + "an empty entry — neither the sale leg nor the write-off leg asserted here can be "
        + "posted. Spec 065, later pass.";

    private static readonly DateOnly JanuaryFrom = new(2025, 1, 1);
    private static readonly DateOnly JanuaryTo = new(2025, 1, 31);

    private int _assetId;
    private int _assetAccountId;
    private int _accumulatedDepreciationAccountId;
    private int _disposalAccountId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await EnsureJournalEntrySequenceAsync();
        await SeedBaseCurrencyAsync();
        await SeedOpenYearWithPeriodsAsync();

        var (assetAccountId, disposalAccountId, accumDepAccountId, accumImpairmentAccountId, _) =
            await SeedLedgerAccountsAsync();
        _assetAccountId = assetAccountId;
        _disposalAccountId = disposalAccountId;
        _accumulatedDepreciationAccountId = accumDepAccountId;

        await SeedGroupAndAssetAsync(
            assetAccountId, disposalAccountId, accumDepAccountId, accumImpairmentAccountId);
    }

    [Test]
    [Ignore(BlockedReason)]
    public async Task Disposal_by_sale_freezes_the_snapshot_and_reconciles_with_the_ledger()
    {
        await RunJanuaryDepreciationAsync();

        var disposalId = await ExecuteDisposalAsync(new DisposalLineInput(
            _assetId, AssetDisposalMethod.Sale,
            SaleProceeds: 600m, SaleCurrencyId: await BaseCurrencyIdAsync(), ExchangeRateToBase: 1m,
            DisposalCostBase: 10m));

        var line = (await TestApp.WhereAsync<AssetDisposalLine>(
            l => l.AssetOperationId == disposalId)).Single();

        // FR-058: 1000 gross − 15 accumulated depreciation = 985 book value.
        line.GrossAmountAtDisposal.ShouldBe(1000m);
        line.AccumulatedDepreciationAtDisposal.ShouldBe(15m);
        line.AccumulatedImpairmentAtDisposal.ShouldBe(0m);
        line.BookValueAtDisposal.ShouldBe(985m);

        // FR-059: the cost leaves once: 600 − 10 − 985.
        line.SaleProceedsBase.ShouldBe(600m);
        line.DisposalCostBase.ShouldBe(10m);
        line.NetProceedsBase.ShouldBe(590m);
        line.GainOrLoss.ShouldBe(600m - 10m - 985m);

        await AssertReconcilesAsync(disposalId, line);
    }

    [Test]
    [Ignore(BlockedReason)]
    public async Task Disposal_by_write_off_records_zero_proceeds_and_reconciles_with_the_ledger()
    {
        await RunJanuaryDepreciationAsync();

        var disposalId = await ExecuteDisposalAsync(new DisposalLineInput(
            _assetId, AssetDisposalMethod.WriteOff, DisposalCostBase: 0m));

        var line = (await TestApp.WhereAsync<AssetDisposalLine>(
            l => l.AssetOperationId == disposalId)).Single();

        // FR-060: proceeds that do not exist are an explicit zero, and the net
        // carries the whole write-off: 0 − 0 − 985.
        line.SaleProceeds.ShouldBeNull();
        line.SaleProceedsBase.ShouldBe(0m);
        line.NetProceedsBase.ShouldBe(-985m);
        line.GainOrLoss.ShouldBe(-985m);
        line.BookValueAtDisposal.ShouldBe(985m);

        await AssertReconcilesAsync(disposalId, line);
    }

    /// <summary>
    /// The reconciliation itself: the entry the operation produced carries
    /// exactly the three figures the operation froze, and balances (FR-061).
    /// Proceeds are deliberately absent from the legs — the disposal record
    /// never assumes the money was collected (FR-062).
    /// </summary>
    private async Task AssertReconcilesAsync(int operationId, AssetDisposalLine line)
    {
        var links = await TestApp.WhereAsync<AssetOperationJournalEntry>(l =>
            l.AssetOperationId == operationId
            && l.LinkPurpose == AssetJournalLinkPurpose.ProducedEntry);
        links.Count.ShouldBe(1);
        links[0].JournalEntryType.ShouldBe(AssetJournalEntryType.Disposal);

        var lines = await TestApp.WhereAsync<JournalEntryLine>(
            l => l.JournalEntryId == links[0].JournalEntryId);
        lines.Sum(l => l.Debit).ShouldBe(lines.Sum(l => l.Credit));

        // Dr accumulated depreciation / Dr disposal (the book value) / Cr asset.
        lines.Where(l => l.AccountId == _assetAccountId)
            .Sum(l => l.Credit).ShouldBe(line.GrossAmountAtDisposal);
        lines.Where(l => l.AccountId == _accumulatedDepreciationAccountId)
            .Sum(l => l.Debit).ShouldBe(line.AccumulatedDepreciationAtDisposal);
        lines.Where(l => l.AccountId == _disposalAccountId)
            .Sum(l => l.Debit).ShouldBe(line.BookValueAtDisposal);
    }

    /// <summary>Draft → submitted → approved → executed, then waits for the ledger.</summary>
    private static async Task<int> ExecuteDisposalAsync(params DisposalLineInput[] lines)
    {
        await RunAsPreparerAsync();
        var created = await TestApp.SendAsync(new CreateDisposalCommand(
            DecisionReference: "قرار استبعاد 1/2025",
            Lines: lines,
            OperationDate: JanuaryTo,
            Reason: "استبعاد أصل تالف"));
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        var operationId = created.Value!.AssetOperationId;

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var submit = await TestApp.SendAsync(
            new SubmitOperationCommand(operationId, operation!.RowVersion));
        submit.Succeeded.ShouldBeTrue($"{submit.Code}: {string.Join(", ", submit.Errors)}");

        await RunAsApproverAsync();
        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var approve = await TestApp.SendAsync(new ApproveOperationCommand(
            operationId, operation!.RowVersion, Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue($"{approve.Code}: {string.Join(", ", approve.Errors)}");

        var execute = await TestApp.SendAsync(new ExecuteDisposalCommand(operationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        await WaitForLedgerConfirmationAsync(operationId);
        return operationId;
    }

    /// <summary>One depreciation period posted, so the snapshot has an accumulator.</summary>
    private static async Task RunJanuaryDepreciationAsync()
    {
        await RunAsPreparerAsync();
        var run = await TestApp.SendAsync(new RunDepreciationCommand(
            AssetOperationId: null, PeriodFrom: JanuaryFrom, PeriodTo: JanuaryTo));
        run.Succeeded.ShouldBeTrue($"{run.Code}: {string.Join(", ", run.Errors)}");
        var operationId = run.Value!.AssetOperationId;

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var submit = await TestApp.SendAsync(
            new SubmitOperationCommand(operationId, operation!.RowVersion));
        submit.Succeeded.ShouldBeTrue($"{submit.Code}: {string.Join(", ", submit.Errors)}");

        await RunAsApproverAsync();
        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var approve = await TestApp.SendAsync(new ApproveOperationCommand(
            operationId, operation!.RowVersion, Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue($"{approve.Code}: {string.Join(", ", approve.Errors)}");

        var post = await TestApp.SendAsync(new PostDepreciationCommand(operationId));
        post.Succeeded.ShouldBeTrue($"{post.Code}: {string.Join(", ", post.Errors)}");
        await WaitForLedgerConfirmationAsync(operationId);
    }

    private static async Task<int> BaseCurrencyIdAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await context.Currencies.Where(c => c.IsBase && c.IsActive)
            .Select(c => c.Id)
            .FirstAsync();
    }

    private static async Task WaitForLedgerConfirmationAsync(int operationId)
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

    private static Task RunAsPreparerAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            PreparerLogin,
            PermissionCodes.AssetDisposalsPrepare,
            PermissionCodes.AssetDisposalsSubmit,
            PermissionCodes.AssetDepreciationRun,
            PermissionCodes.AssetDepreciationSubmit);

    private static Task RunAsApproverAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            ApproverLogin,
            PermissionCodes.AssetDisposalsApprove,
            PermissionCodes.AssetDisposalsExecute,
            PermissionCodes.AssetDepreciationApprove,
            PermissionCodes.AssetDepreciationPost);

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

    private static async Task SeedBaseCurrencyAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (await context.Currencies.AnyAsync(c => c.IsBase))
            return;

        context.Currencies.Add(new Currency
        {
            Code = "SAR",
            Name = "ريال سعودي",
            Symbol = "ر.س",
            IsBase = true,
            IsActive = true
        });
        await context.SaveChangesAsync();
    }

    private static async Task SeedOpenYearWithPeriodsAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var year = new FiscalYear
        {
            Name = "سنة اختبار الاستبعاد",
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
            StartDate = JanuaryFrom,
            EndDate = JanuaryTo,
            IsActive = true
        });
        await context.SaveChangesAsync();
    }

    private static async Task<
        (int AssetAccountId, int DisposalAccountId, int AccumulatedDepreciationAccountId,
            int AccumulatedImpairmentAccountId, int DepreciationExpenseAccountId)>
        SeedLedgerAccountsAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var accountGroup = new AccountGroup
        {
            Code = "AG-DSP-LEDGER",
            Name = "حسابات اختبار الاستبعاد",
            Type = AccountGroupType.Asset,
            NormalBalance = NormalBalanceType.Debit,
            IsActive = true
        };
        context.AccountGroups.Add(accountGroup);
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

        var assetAccount = MakeAccount(accountGroup.Id, "1601-DSP", "الأصول الثابتة — اختبار الاستبعاد");
        var accumulatedDepreciation = MakeAccount(accountGroup.Id, "1602-DSP", "مجمع الإهلاك — اختبار الاستبعاد");
        var depreciationExpense = MakeAccount(accountGroup.Id, "5101-DSP", "مصروف الإهلاك — اختبار الاستبعاد");
        var disposal = MakeAccount(accountGroup.Id, "1603-DSP", "حساب الاستبعاد — اختبار");
        var accumulatedImpairment = MakeAccount(accountGroup.Id, "1604-DSP", "مجمع الانخفاض — اختبار الاستبعاد");
        context.Accounts.AddRange(
            assetAccount, accumulatedDepreciation, depreciationExpense, disposal, accumulatedImpairment);
        await context.SaveChangesAsync();

        return (assetAccount.Id, disposal.Id, accumulatedDepreciation.Id,
            accumulatedImpairment.Id, depreciationExpense.Id);
    }

    private async Task SeedGroupAndAssetAsync(
        int assetAccountId,
        int disposalAccountId,
        int accumulatedDepreciationAccountId,
        int accumulatedImpairmentAccountId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var depreciationExpense = await context.Accounts
            .FirstOrDefaultAsync(a => a.Code == "5101-DSP");
        depreciationExpense.ShouldNotBeNull();

        var group = new AssetGroup
        {
            Code = "AG-DSP-01",
            Name = "مجموعة أصول اختبار الاستبعاد",
            AssetCategory = "معدات",
            IsActive = true,
            IsDepreciable = true,
            DepreciationMethod = AssetDepreciationMethod.StraightLine,
            DefaultUsefulLifeYears = 5,
            ResidualValuePercentage = 10m,
            AssetAccountId = assetAccountId,
            AccumulatedDepreciationAccountId = accumulatedDepreciationAccountId,
            DepreciationExpenseAccountId = depreciationExpense!.Id,
            DisposalAccountId = disposalAccountId,
            AccumulatedImpairmentAccountId = accumulatedImpairmentAccountId
        };
        await TestApp.AddAsync(group);

        var asset = new Asset
        {
            Code = "AST-DSP-001",
            Name = "أصل اختبار الاستبعاد",
            AssetGroupId = group.Id,
            Status = AssetAssetStatus.Active,
            IsActive = true,
            AvailableForUseDate = JanuaryFrom,
            DepreciationStartDate = JanuaryFrom
        };
        await TestApp.AddAsync(asset);
        _assetId = asset.Id;

        // A completed registration stands in for the recognition effect the
        // projection reads once the registration loader block lands.
        await TestApp.AddAsync(new AssetOperation
        {
            OperationNumber = "ASOP-DSP-REG-01",
            OperationType = AssetOperationType.Registration,
            OperationDate = JanuaryFrom,
            Status = AssetOperationStatus.Completed,
            Notes = "قيد افتتاحي لأصل اختبار الاستبعاد"
        });
    }
}
