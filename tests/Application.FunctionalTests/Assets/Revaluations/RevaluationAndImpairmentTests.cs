using ERP_Government.Application.Assets.Depreciation.Commands.PostDepreciation;
using ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;
using ERP_Government.Application.Assets.Impairments.Commands.AddImpairmentLine;
using ERP_Government.Application.Assets.Impairments.Commands.CreateImpairment;
using ERP_Government.Application.Assets.Impairments.Commands.ExecuteImpairment;
using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Revaluations.Commands.AddRevaluationLine;
using ERP_Government.Application.Assets.Revaluations.Commands.CreateRevaluation;
using ERP_Government.Application.Assets.Revaluations.Commands.ExecuteRevaluation;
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

namespace ERP_Government.Application.FunctionalTests.Assets.Revaluations;

/// <summary>
/// T124 / FR-066–FR-075: one asset is valued up by a revaluation, down by a
/// recognised impairment, then partially recovered — every movement reaching the
/// ledger with its own balanced entry — and a later depreciation charge is
/// computed on the revalued, impaired book value while the already executed
/// movements stay byte-for-byte untouched.
/// </summary>
/// <remarks>
/// Respawn wipes the master data the ledger depends on, so the fixture arranges
/// its own open fiscal year (posting refuses a non-Open year), periods, base
/// currency, operation and journal sequences, chart of accounts, group, and
/// asset. Every operation in the chain is dated 2025-01-31, after the January
/// depreciation and inside the January period; only the February depreciation
/// run crosses into the second period.
/// </remarks>
[TestFixture]
public class RevaluationAndImpairmentTests : TestBase
{
    private const string PreparerLogin = "assets.valuation.preparer@local";
    private const string ApproverLogin = "assets.valuation.approver@local";

    private const string BlockedReason =
        "blocked: AssetValuationService.LoadEffectsAsync still loads no registration or depreciation "
        + "effects (those loader blocks are unassigned), so the projection reports zero gross and "
        + "accumulated amounts: RunDepreciation skips the asset, every before/after snapshot in this "
        + "chain reads wrong, and the legs asserted here can never be posted. Spec 065, later pass.";

    private static readonly DateOnly JanuaryFrom = new(2025, 1, 1);
    private static readonly DateOnly JanuaryTo = new(2025, 1, 31);
    private static readonly DateOnly FebruaryFrom = new(2025, 2, 1);
    private static readonly DateOnly FebruaryTo = new(2025, 2, 28);

    private int _assetId;
    private int _assetGroupId;
    private int _assetAccountId;
    private int _accumulatedImpairmentAccountId;
    private int _disposalAccountId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await EnsureJournalEntrySequenceAsync();
        await SeedBaseCurrencyAsync();
        await SeedOpenYearWithPeriodsAsync();

        var (assetAccountId, disposalAccountId, accumImpairmentAccountId, _) =
            await SeedLedgerAccountsAsync();
        _assetAccountId = assetAccountId;
        _disposalAccountId = disposalAccountId;
        _accumulatedImpairmentAccountId = accumImpairmentAccountId;

        await SeedGroupAndAssetAsync(
            assetAccountId, disposalAccountId, accumImpairmentAccountId);

        await RunAsPreparerAsync();
    }

    [Test]
    [Ignore(BlockedReason)]
    public async Task Revaluation_impairment_and_recovery_each_reach_the_ledger()
    {
        var (revaluationId, impairmentId, _) = await BuildValuedStateAsync();

        // FR-066–FR-068: the stored before/after snapshot of the upward revaluation.
        var revaluationLines = await TestApp.WhereAsync<AssetRevaluationLine>(
            l => l.AssetOperationId == revaluationId);
        revaluationLines.Count.ShouldBe(1);
        var revaluationLine = revaluationLines[0];
        revaluationLine.OldGrossAmount.ShouldBe(1000m);
        revaluationLine.OldAccumulatedDepreciation.ShouldBe(15m);
        revaluationLine.OldBookValue.ShouldBe(985m);
        revaluationLine.NewGrossAmount.ShouldBe(1400m);
        revaluationLine.NewAccumulatedDepreciation.ShouldBe(15m);
        revaluationLine.NewBookValue.ShouldBe(1385m);
        revaluationLine.RevaluationAmount.ShouldBe(400m);
        revaluationLine.ReserveImpact.ShouldBe(400m);
        revaluationLine.SurplusDeficitImpact.ShouldBe(0m);

        // The up-leg balances through the disposal account: Dr asset 400 / Cr disposal 400.
        await AssertLedgerEffectAsync(revaluationId, AssetJournalEntryType.Revaluation,
            (_assetAccountId, 400m, 0m), (_disposalAccountId, 0m, 400m));

        // FR-070–FR-074: the recognised loss.
        var impairmentLines = await TestApp.WhereAsync<AssetImpairmentLine>(
            l => l.AssetOperationId == impairmentId);
        impairmentLines.Count.ShouldBe(1);
        var impairmentLine = impairmentLines[0];
        impairmentLine.CarryingAmountBefore.ShouldBe(1385m);
        impairmentLine.CarryingAmountAfter.ShouldBe(1285m);
        impairmentLine.ReserveImpact.ShouldBe(0m);
        impairmentLine.SurplusDeficitImpact.ShouldBe(-100m);

        // Recognition: Cr accumulated impairment 100 / Dr disposal 100.
        await AssertLedgerEffectAsync(impairmentId, AssetJournalEntryType.Impairment,
            (_disposalAccountId, 100m, 0m), (_accumulatedImpairmentAccountId, 0m, 100m));

        // FR-075: a partial recovery, bounded by the ceiling on the value after it.
        await RunAsPreparerAsync();
        var createRecovery = await TestApp.SendAsync(new CreateImpairmentCommand(
            ImpairmentAction: AssetImpairmentAction.Recover,
            AssessmentBasis: AssetImpairmentAssessmentBasis.ValueInUse,
            AssessorName: "مقيّم الاختبار",
            ReportNumber: "IM-2025-02",
            ReportDate: new DateOnly(2025, 1, 30),
            OperationDate: JanuaryTo));
        createRecovery.Succeeded.ShouldBeTrue(
            $"{createRecovery.Code}: {string.Join(", ", createRecovery.Errors)}");
        var recoveryId = createRecovery.Value!.AssetOperationId;

        var addRecovery = await TestApp.SendAsync(new AddImpairmentLineCommand(
            AssetOperationId: recoveryId,
            AssetId: _assetId,
            Amount: 50m,
            RecoverableAmount: 1335m,
            RecoveryCeiling: 1400m,
            Reason: "استرداد جزئي بعد الإصلاح"));
        addRecovery.Succeeded.ShouldBeTrue(
            $"{addRecovery.Code}: {string.Join(", ", addRecovery.Errors)}");

        await SubmitAndApproveAsync(recoveryId);
        var executeRecovery = await TestApp.SendAsync(new ExecuteImpairmentCommand(recoveryId));
        executeRecovery.Succeeded.ShouldBeTrue(
            $"{executeRecovery.Code}: {string.Join(", ", executeRecovery.Errors)}");
        await WaitForLedgerConfirmationAsync(recoveryId);

        var recoveryLines = await TestApp.WhereAsync<AssetImpairmentLine>(
            l => l.AssetOperationId == recoveryId);
        recoveryLines.Count.ShouldBe(1);
        recoveryLines[0].CarryingAmountBefore.ShouldBe(1285m);
        recoveryLines[0].CarryingAmountAfter.ShouldBe(1335m);
        // R23: the ceiling is derived on the server from the recorded history —
        // gross 1000 + net revaluation 400 − accumulated depreciation 15 = 1385 —
        // never copied from the client's stated 1400.
        recoveryLines[0].RecoveryCeiling.ShouldBe(1385m);
        recoveryLines[0].ReserveImpact.ShouldBe(50m);
        recoveryLines[0].SurplusDeficitImpact.ShouldBe(0m);

        // The recovery reverses the recognition's leg: Dr accumImp 50 / Cr disposal 50.
        await AssertLedgerEffectAsync(recoveryId, AssetJournalEntryType.Impairment,
            (_accumulatedImpairmentAccountId, 50m, 0m), (_disposalAccountId, 0m, 50m));

        // FR-014a: the earlier movements stayed finished and untouched by the recovery.
        var finishedRevaluation = await TestApp.FindAsync<AssetOperation>(revaluationId);
        finishedRevaluation.ShouldNotBeNull();
        finishedRevaluation!.Status.ShouldBe(AssetOperationStatus.Completed);
        var finishedImpairment = await TestApp.FindAsync<AssetOperation>(impairmentId);
        finishedImpairment.ShouldNotBeNull();
        finishedImpairment!.Status.ShouldBe(AssetOperationStatus.Completed);
    }

    [Test]
    [Ignore(BlockedReason)]
    public async Task Future_depreciation_moves_while_executed_movements_remain_unchanged()
    {
        var (revaluationId, _, januaryOperationId) = await BuildValuedStateAsync();

        var revaluationBefore = await TestApp.WhereAsync<AssetRevaluationLine>(
            l => l.AssetOperationId == revaluationId);
        revaluationBefore.Count.ShouldBe(1);
        var linksBefore = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.AssetOperationId == revaluationId);
        linksBefore.Count.ShouldBe(1);
        var journalLinesBefore = await TestApp.WhereAsync<JournalEntryLine>(
            l => l.JournalEntryId == linksBefore[0].JournalEntryId);
        var operationBefore = await TestApp.FindAsync<AssetOperation>(revaluationId);
        operationBefore.ShouldNotBeNull();

        // The February charge is computed on the revalued, impaired book value:
        // 1400 gross − 15 accumulated depreciation − 100 impairment = 1285.
        var februaryOperationId = await RunAndPostDepreciationAsync(FebruaryFrom, FebruaryTo);

        var februaryLines = await TestApp.WhereAsync<AssetDepreciationLine>(
            l => l.AssetOperationId == februaryOperationId);
        februaryLines.Count.ShouldBe(1);
        februaryLines[0].CarryingAmountBefore.ShouldBe(1285m);
        februaryLines[0].Amount.ShouldBeGreaterThan(0m);

        var januaryLines = await TestApp.WhereAsync<AssetDepreciationLine>(
            l => l.AssetOperationId == januaryOperationId);
        januaryLines.Count.ShouldBe(1);
        februaryLines[0].Amount.ShouldNotBe(januaryLines[0].Amount);

        // An executed movement is immutable: the run may not rewrite it.
        var revaluationAfter = await TestApp.WhereAsync<AssetRevaluationLine>(
            l => l.AssetOperationId == revaluationId);
        revaluationAfter.Count.ShouldBe(1);
        revaluationAfter[0].NewGrossAmount.ShouldBe(revaluationBefore[0].NewGrossAmount);
        revaluationAfter[0].NewBookValue.ShouldBe(revaluationBefore[0].NewBookValue);
        revaluationAfter[0].RevaluationAmount.ShouldBe(revaluationBefore[0].RevaluationAmount);
        revaluationAfter[0].RowVersion.ShouldBe(revaluationBefore[0].RowVersion);

        var linksAfter = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.AssetOperationId == revaluationId);
        linksAfter.Count.ShouldBe(1);
        linksAfter[0].JournalEntryId.ShouldBe(linksBefore[0].JournalEntryId);
        linksAfter[0].JournalEntryType.ShouldBe(linksBefore[0].JournalEntryType);

        var journalLinesAfter = await TestApp.WhereAsync<JournalEntryLine>(
            l => l.JournalEntryId == linksAfter[0].JournalEntryId);
        ShapeOf(journalLinesAfter).ShouldBe(ShapeOf(journalLinesBefore));

        var operationAfter = await TestApp.FindAsync<AssetOperation>(revaluationId);
        operationAfter.ShouldNotBeNull();
        operationAfter!.Status.ShouldBe(AssetOperationStatus.Completed);
        operationAfter.ExecutedById.ShouldBe(operationBefore!.ExecutedById);
        operationAfter.RowVersion.ShouldBe(operationBefore.RowVersion);
    }

    /// <summary>
    /// The chain up to a recognised impairment: January depreciation posted, an
    /// upward revaluation executed, and a loss recognised — each confirmed by the
    /// ledger before the next movement reads the projection.
    /// </summary>
    private async Task<(int RevaluationId, int ImpairmentId, int JanuaryOperationId)>
        BuildValuedStateAsync()
    {
        var januaryOperationId = await RunAndPostDepreciationAsync(JanuaryFrom, JanuaryTo);

        await RunAsPreparerAsync();
        var createRevaluation = await TestApp.SendAsync(new CreateRevaluationCommand(
            AssetGroupId: _assetGroupId,
            MeasurementBasis: AssetRevaluationMeasurementBasis.FairValue,
            AccumulatedAmountsTreatment: AssetAccumulatedAmountsTreatment.RestateGross,
            AppraiserName: "مقيّم الاختبار",
            ReportNumber: "RV-2025-01",
            ReportDate: new DateOnly(2025, 1, 25),
            OperationDate: JanuaryTo));
        createRevaluation.Succeeded.ShouldBeTrue(
            $"{createRevaluation.Code}: {string.Join(", ", createRevaluation.Errors)}");
        var revaluationId = createRevaluation.Value!.AssetOperationId;

        var addRevaluationLine = await TestApp.SendAsync(new AddRevaluationLineCommand(
            AssetOperationId: revaluationId,
            AssetId: _assetId,
            NewGrossAmount: 1400m,
            NewAccumulatedDepreciation: 15m,
            NewAccumulatedImpairment: 0m,
            NewBookValue: 1385m));
        addRevaluationLine.Succeeded.ShouldBeTrue(
            $"{addRevaluationLine.Code}: {string.Join(", ", addRevaluationLine.Errors)}");

        await SubmitAndApproveAsync(revaluationId);
        var executeRevaluation = await TestApp.SendAsync(
            new ExecuteRevaluationCommand(revaluationId));
        executeRevaluation.Succeeded.ShouldBeTrue(
            $"{executeRevaluation.Code}: {string.Join(", ", executeRevaluation.Errors)}");

        // FR-014a: execution marks the document; only the ledger confirmation completes it.
        var operation = await TestApp.FindAsync<AssetOperation>(revaluationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.ExecutedById.ShouldBe(TestApp.GetUserId());
        await WaitForLedgerConfirmationAsync(revaluationId);

        await RunAsPreparerAsync();
        var createImpairment = await TestApp.SendAsync(new CreateImpairmentCommand(
            ImpairmentAction: AssetImpairmentAction.Recognise,
            AssessmentBasis: AssetImpairmentAssessmentBasis.ValueInUse,
            AssessorName: "مقيّم الاختبار",
            ReportNumber: "IM-2025-01",
            ReportDate: new DateOnly(2025, 1, 28),
            OperationDate: JanuaryTo));
        createImpairment.Succeeded.ShouldBeTrue(
            $"{createImpairment.Code}: {string.Join(", ", createImpairment.Errors)}");
        var impairmentId = createImpairment.Value!.AssetOperationId;

        var addImpairmentLine = await TestApp.SendAsync(new AddImpairmentLineCommand(
            AssetOperationId: impairmentId,
            AssetId: _assetId,
            Amount: 100m,
            RecoverableAmount: 1285m,
            RecoveryCeiling: null,
            Reason: "تلف جزئي في محرك الوحدة"));
        addImpairmentLine.Succeeded.ShouldBeTrue(
            $"{addImpairmentLine.Code}: {string.Join(", ", addImpairmentLine.Errors)}");

        await SubmitAndApproveAsync(impairmentId);
        var executeImpairment = await TestApp.SendAsync(
            new ExecuteImpairmentCommand(impairmentId));
        executeImpairment.Succeeded.ShouldBeTrue(
            $"{executeImpairment.Code}: {string.Join(", ", executeImpairment.Errors)}");

        operation = await TestApp.FindAsync<AssetOperation>(impairmentId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.ExecutedById.ShouldBe(TestApp.GetUserId());
        await WaitForLedgerConfirmationAsync(impairmentId);

        return (revaluationId, impairmentId, januaryOperationId);
    }

    /// <summary>Runs one depreciation period, then drives it through submit, approve, and post.</summary>
    private static async Task<int> RunAndPostDepreciationAsync(DateOnly from, DateOnly to)
    {
        await RunAsPreparerAsync();
        var run = await TestApp.SendAsync(new RunDepreciationCommand(
            AssetOperationId: null, PeriodFrom: from, PeriodTo: to));
        run.Succeeded.ShouldBeTrue($"{run.Code}: {string.Join(", ", run.Errors)}");
        var operationId = run.Value!.AssetOperationId;

        await SubmitAndApproveAsync(operationId);
        var post = await TestApp.SendAsync(new PostDepreciationCommand(operationId));
        post.Succeeded.ShouldBeTrue($"{post.Code}: {string.Join(", ", post.Errors)}");
        await WaitForLedgerConfirmationAsync(operationId);
        return operationId;
    }

    private static async Task SubmitAndApproveAsync(int operationId)
    {
        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var submit = await TestApp.SendAsync(
            new SubmitOperationCommand(operationId, operation!.RowVersion));
        submit.Succeeded.ShouldBeTrue($"{submit.Code}: {string.Join(", ", submit.Errors)}");

        // Separation of duties (FR-013): the approver is never the preparer.
        await RunAsApproverAsync();

        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var approve = await TestApp.SendAsync(
            new ApproveOperationCommand(operationId, operation!.RowVersion, Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue($"{approve.Code}: {string.Join(", ", approve.Errors)}");
    }

    /// <summary>
    /// Waits for the outbox to confirm the operation's entry (FR-014a) and reports
    /// the pending message's state when the confirmation never arrives.
    /// </summary>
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

    /// <summary>
    /// Asserts the operation produced exactly one entry of the given effect with
    /// precisely the expected balanced legs (order-insensitive).
    /// </summary>
    private static async Task AssertLedgerEffectAsync(
        int operationId,
        AssetJournalEntryType effect,
        params (int AccountId, decimal Debit, decimal Credit)[] expected)
    {
        var links = await TestApp.WhereAsync<AssetOperationJournalEntry>(l =>
            l.AssetOperationId == operationId
            && l.LinkPurpose == AssetJournalLinkPurpose.ProducedEntry);
        links.Count.ShouldBe(1);
        links[0].JournalEntryType.ShouldBe(effect);

        var lines = await TestApp.WhereAsync<JournalEntryLine>(
            l => l.JournalEntryId == links[0].JournalEntryId);
        ShapeOf(lines).ShouldBe(
            expected
                .OrderBy(t => t.AccountId)
                .ThenBy(t => t.Debit)
                .Select(t => (t.AccountId, t.Debit, t.Credit))
                .ToList(),
            $"قيود العملية {operationId}");
        lines.Sum(l => l.Debit).ShouldBe(lines.Sum(l => l.Credit));
    }

    private static List<(int AccountId, decimal Debit, decimal Credit)> ShapeOf(
        IEnumerable<JournalEntryLine> lines) =>
        lines
            .OrderBy(l => l.Sequence)
            .Select(l => (l.AccountId, l.Debit, l.Credit))
            .ToList();

    private static Task RunAsPreparerAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            PreparerLogin,
            PermissionCodes.AssetDepreciationRun,
            PermissionCodes.AssetDepreciationSubmit,
            PermissionCodes.AssetRevaluationsPrepare,
            PermissionCodes.AssetRevaluationsSubmit,
            PermissionCodes.AssetImpairmentsPrepare,
            PermissionCodes.AssetImpairmentsSubmit);

    private static Task RunAsApproverAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            ApproverLogin,
            PermissionCodes.AssetDepreciationApprove,
            PermissionCodes.AssetDepreciationPost,
            PermissionCodes.AssetRevaluationsApprove,
            PermissionCodes.AssetRevaluationsExecute,
            PermissionCodes.AssetImpairmentsApprove,
            PermissionCodes.AssetImpairmentsExecute);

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
            Name = "سنة اختبار التقييم",
            YearNumber = 2025,
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 12, 31),
            Status = FiscalYearStatus.Open,
            IsActive = true
        };
        context.FiscalYears.Add(year);
        await context.SaveChangesAsync();

        context.FiscalPeriods.AddRange(
            new FiscalPeriod
            {
                FiscalYearId = year.Id,
                PeriodNumber = 1,
                Name = "يناير 2025",
                StartDate = JanuaryFrom,
                EndDate = JanuaryTo,
                IsActive = true
            },
            new FiscalPeriod
            {
                FiscalYearId = year.Id,
                PeriodNumber = 2,
                Name = "فبراير 2025",
                StartDate = FebruaryFrom,
                EndDate = FebruaryTo,
                IsActive = true
            });
        await context.SaveChangesAsync();
    }

    private static async Task<
        (int AssetAccountId, int DisposalAccountId, int AccumulatedImpairmentAccountId, int DepreciationExpenseAccountId)>
        SeedLedgerAccountsAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var accountGroup = new AccountGroup
        {
            Code = "AG-VAL-LEDGER",
            Name = "حسابات اختبار التقييم",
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

        var assetAccount = MakeAccount(accountGroup.Id, "1601-VAL", "الأصول الثابتة — اختبار");
        var accumulatedDepreciation = MakeAccount(accountGroup.Id, "1602-VAL", "مجمع الإهلاك — اختبار");
        var depreciationExpense = MakeAccount(accountGroup.Id, "5101-VAL", "مصروف الإهلاك — اختبار");
        var disposal = MakeAccount(accountGroup.Id, "1603-VAL", "حساب التخلص — اختبار");
        var accumulatedImpairment = MakeAccount(accountGroup.Id, "1604-VAL", "مجمع الانخفاض — اختبار");
        context.Accounts.AddRange(
            assetAccount, accumulatedDepreciation, depreciationExpense, disposal, accumulatedImpairment);
        await context.SaveChangesAsync();

        return (assetAccount.Id, disposal.Id, accumulatedImpairment.Id, depreciationExpense.Id);
    }

    private async Task SeedGroupAndAssetAsync(
        int assetAccountId,
        int disposalAccountId,
        int accumulatedImpairmentAccountId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var accumulatedDepreciation = await context.Accounts
            .FirstOrDefaultAsync(a => a.Code == "1602-VAL");
        var depreciationExpense = await context.Accounts
            .FirstOrDefaultAsync(a => a.Code == "5101-VAL");
        accumulatedDepreciation.ShouldNotBeNull();
        depreciationExpense.ShouldNotBeNull();

        var group = new AssetGroup
        {
            Code = "AG-VAL-01",
            Name = "مجموعة أصول اختبار التقييم",
            AssetCategory = "معدات",
            IsActive = true,
            IsDepreciable = true,
            DepreciationMethod = AssetDepreciationMethod.StraightLine,
            DefaultUsefulLifeYears = 5,
            ResidualValuePercentage = 10m,
            AssetAccountId = assetAccountId,
            AccumulatedDepreciationAccountId = accumulatedDepreciation!.Id,
            DepreciationExpenseAccountId = depreciationExpense!.Id,
            DisposalAccountId = disposalAccountId,
            AccumulatedImpairmentAccountId = accumulatedImpairmentAccountId
        };
        await TestApp.AddAsync(group);
        _assetGroupId = group.Id;

        var asset = new Asset
        {
            Code = "AST-VAL-001",
            Name = "أصل اختبار التقييم",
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
            OperationNumber = "ASOP-VAL-REG-01",
            OperationType = AssetOperationType.Registration,
            OperationDate = JanuaryFrom,
            Status = AssetOperationStatus.Completed,
            Notes = "قيد افتتاحي لأصل الاختبار"
        });
    }
}
