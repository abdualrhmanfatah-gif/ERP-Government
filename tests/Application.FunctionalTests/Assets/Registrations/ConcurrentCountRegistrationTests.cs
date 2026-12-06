using System.Collections.Concurrent;
using ERP_Government.Application.Assets.Counts.Commands.CompleteCount;
using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Assets.Counts.Commands.ReviewCount;
using ERP_Government.Application.Assets.Counts.Commands.StartCount;
using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;
using ERP_Government.Application.Assets.Registrations.Commands.CreateRegistration;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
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

namespace ERP_Government.Application.FunctionalTests.Assets.Registrations;

/// <summary>
/// T070 / FR-039c: two registration documents race to settle the same
/// unregistered-found count line — at most one may add a line that creates the
/// card, and the executed winner produces exactly one asset, never two.
/// </summary>
[Ignore("""
not executed in this pass: the environment skipped the SQL Server-backed
Application.FunctionalTests run. The files compile with the suite and follow the
fixtures the executed tests use (AssetTestFixtures / counts / operations).
Spec 065, later Docker-enabled pass.
""")]
[TestFixture]
public class ConcurrentCountRegistrationTests : TestBase
{
    private const string PreparerLogin = "assets.countreg.preparer@local";
    private const string ApproverLogin = "assets.countreg.approver@local";
    private const string ReviewerLogin = "assets.countreg.reviewer@local";
    private const string SettlerLoginOne = "assets.countreg.settler1@local";
    private const string SettlerLoginTwo = "assets.countreg.settler2@local";

    private static readonly DateOnly OperationDate = new(2025, 1, 20);

    private int _baseCurrencyId;
    private int _assetGroupId;
    private int _counterAccountId;
    private int _countOperationId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();
        AssetTestFixtures.ResetPreparedUsers();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await AssetTestFixtures.EnsureAssetSequenceAsync();
        _baseCurrencyId = await SeedBaseCurrencyAsync();
        var (groupId, counterAccountId) = await SeedGroupAsync();
        _assetGroupId = groupId;
        _counterAccountId = counterAccountId;

        _countOperationId = await SeedCountedFoundItemAsync();
    }

    [Test]
    public async Task Two_concurrent_registrations_of_one_found_count_line_yield_exactly_one_asset()
    {
        // Two independent registration documents, prepared and approved separately.
        await RunAsUserWithRegistrationsAsync(SettlerLoginOne);
        var firstDocument = await CreateRegistrationDocumentAsync();
        await RunAsUserWithRegistrationsAsync(SettlerLoginTwo);
        var secondDocument = await CreateRegistrationDocumentAsync();

        // The race for the found line itself: both run concurrently, each in its own
        // scope, transaction, and claim re-read (FR-039c).
        var outcomes = new ConcurrentBag<Result<int>>();
        await Task.WhenAll(
            Task.Run(async () =>
            {
                await RunAsUserWithRegistrationsAsync(SettlerLoginOne);
                outcomes.Add(await TestApp.SendAsync(new AddRegistrationLineCommand(
                    AssetOperationId: firstDocument,
                    AssetId: null,
                    SourceAssetReceiptLineId: null,
                    SourceCountLineId: _countLineId,
                    AssetGroupId: _assetGroupId,
                    AcquisitionType: AssetAcquisitionType.Purchase,
                    AcquisitionDate: null,
                    SourcePartyId: null,
                    DocumentNumber: "تسجيل الموجود غير المسجَّل 1",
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
                    Notes: null)));
            }),
            Task.Run(async () =>
            {
                await RunAsUserWithRegistrationsAsync(SettlerLoginTwo);
                outcomes.Add(await TestApp.SendAsync(new AddRegistrationLineCommand(
                    AssetOperationId: secondDocument,
                    AssetId: null,
                    SourceAssetReceiptLineId: null,
                    SourceCountLineId: _countLineId,
                    AssetGroupId: _assetGroupId,
                    AcquisitionType: AssetAcquisitionType.Purchase,
                    AcquisitionDate: null,
                    SourcePartyId: null,
                    DocumentNumber: "تسجيل الموجود غير المسجَّل 2",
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
                    Notes: null)));
            }));

        outcomes.Count.ShouldBe(2);
        var winners = outcomes.Where(o => o.Succeeded).ToList();
        winners.Count.ShouldBe(1, "سطر الجرد الواحد يُسوَّى مرة واحدة فقط");

        // Exactly one line claims the count line.
        var claimedLines = await TestApp.WhereAsync<AssetRegistrationLine>(
            l => l.SourceCountLineId == _countLineId);
        claimedLines.Count.ShouldBe(1);

        // And exactly one card was born from the found item — once the winner settles.
        var winnerOperationId = (await TestApp.WhereAsync<AssetRegistrationLine>(
                l => l.SourceCountLineId == _countLineId)).Single().AssetOperationId;

        await RunAsUserWithRegistrationsAsync(ApproverLogin);
        var operation = await TestApp.FindAsync<AssetOperation>(winnerOperationId);
        operation.ShouldNotBeNull();
        var submit = await TestApp.SendAsync(new SubmitOperationCommand(
            winnerOperationId, operation!.RowVersion));
        submit.Succeeded.ShouldBeTrue($"{submit.Code}: {string.Join(", ", submit.Errors)}");

        operation = await TestApp.FindAsync<AssetOperation>(winnerOperationId);
        operation.ShouldNotBeNull();
        var approve = await TestApp.SendAsync(new ApproveOperationCommand(
            winnerOperationId, operation!.RowVersion, Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue($"{approve.Code}: {string.Join(", ", approve.Errors)}");

        await RunAsUserWithRegistrationsAsync(SettlerLoginOne);
        var execute = await TestApp.SendAsync(new ExecuteRegistrationCommand(winnerOperationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        var cards = await TestApp.WhereAsync<Asset>(
            a => a.Name == "آلة غير مسجَّلة وجدت بالجرد");
        cards.Count.ShouldBe(1, "الموجود غير المسجَّل لا يولّد إلا بطاقة واحدة");
        cards[0].AssetGroupId.ShouldBe(_assetGroupId);
        cards[0].LocationId.ShouldNotBeNull();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private int _countLineId;

    private async Task<int> CreateRegistrationDocumentAsync()
    {
        var created = await TestApp.SendAsync(new CreateRegistrationCommand(
            OperationDate: OperationDate,
            SourceType: AssetRegistrationSource.Count,
            AccountingMode: AccountingMode.CreateEntry,
            CounterAccountId: _counterAccountId,
            DocumentNumber: null,
            Notes: "تسريف سطر الجرد"));
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        return created.Value!;
    }

    /// <summary>A comprehensive count, counted, reviewed, and completed over its one found line.</summary>
    private async Task<int> SeedCountedFoundItemAsync()
    {
        var locationId = await AssetTestFixtures.CreateLocationAsync("LOC-CC-01");

        await RunAsUserWithCountsAsync(PreparerLogin);
        var started = await TestApp.SendAsync(new StartCountCommand(
            OperationDate: OperationDate,
            CountType: AssetCountType.Comprehensive));
        started.Succeeded.ShouldBeTrue($"{started.Code}: {string.Join(", ", started.Errors)}");
        var countOperationId = started.Value!;

        var recorded = await TestApp.SendAsync(new RecordCountLineCommand(
            AssetOperationId: countOperationId,
            AssetId: null,
            UnregisteredDescription: "آلة غير مسجَّلة وجدت بالجرد",
            ObservedSerialNumber: "SN-CC-01",
            PhysicalLocationId: locationId,
            PhysicalEmployeeId: null,
            PhysicalDepartmentId: null,
            PhysicalCondition: AssetCondition.Serviceable,
            FoundState: AssetCountFoundState.Found,
            DiscrepancyNotes: "موجود بلا سجل"));
        recorded.Succeeded.ShouldBeTrue($"{recorded.Code}: {string.Join(", ", recorded.Errors)}");

        var operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        var submitted = await TestApp.SendAsync(new SubmitOperationCommand(
            countOperationId, operation!.RowVersion));
        submitted.Succeeded.ShouldBeTrue();

        await RunAsUserWithCountsAsync(ApproverLogin);
        operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        var approved = await TestApp.SendAsync(new ApproveOperationCommand(
            countOperationId, operation!.RowVersion, Comments: "معتمد"));
        approved.Succeeded.ShouldBeTrue($"{approved.Code}: {string.Join(", ", approved.Errors)}");

        await RunAsUserWithCountsAsync(ReviewerLogin);
        operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        var reviewed = await TestApp.SendAsync(new ReviewCountCommand(
            countOperationId, operation!.RowVersion));
        reviewed.Succeeded.ShouldBeTrue($"{reviewed.Code}: {string.Join(", ", reviewed.Errors)}");

        operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        var completed = await TestApp.SendAsync(new CompleteCountCommand(
            countOperationId, operation!.RowVersion));
        completed.Succeeded.ShouldBeTrue($"{completed.Code}: {string.Join(", ", completed.Errors)}");

        _countLineId = (await TestApp.WhereAsync<AssetCountLine>(
            l => l.AssetOperationId == countOperationId)).Single(l => l.AssetId is null).Id;
        return countOperationId;
    }

    private static async Task<int> SeedBaseCurrencyAsync()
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

    private static async Task<(int GroupId, int CounterAccountId)> SeedGroupAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var accountGroup = new AccountGroup
        {
            Code = "AG-CC-ASSET",
            Name = "حسابات الموجود — اختبار التزامن",
            Type = AccountGroupType.Asset,
            NormalBalance = NormalBalanceType.Debit,
            IsActive = true
        };
        var counterGroup = new AccountGroup
        {
            Code = "AG-CC-COUNTER",
            Name = "حسابات المقابل — اختبار التزامن",
            Type = AccountGroupType.Liability,
            NormalBalance = NormalBalanceType.Credit,
            IsActive = true
        };
        context.AccountGroups.AddRange(accountGroup, counterGroup);
        await context.SaveChangesAsync();

        var assetAccount = new Account
        {
            Code = "1621-CC",
            Name = "الأصول الثابتة — اختبار التزامن",
            AccountGroupId = accountGroup.Id,
            NormalBalance = NormalBalanceType.Debit,
            IsPostable = true,
            IsActive = true
        };
        var counterAccount = new Account
        {
            Code = "1121-CC",
            Name = "حساب المقابل — اختبار التزامن",
            AccountGroupId = counterGroup.Id,
            NormalBalance = NormalBalanceType.Credit,
            IsPostable = true,
            IsActive = true
        };
        context.Accounts.AddRange(assetAccount, counterAccount);
        await context.SaveChangesAsync();

        var group = new AssetGroup
        {
            Code = "AG-CC-01",
            Name = "مجموعة أصول اختبار التزامن",
            AssetCategory = "آلات",
            IsActive = true,
            IsDepreciable = true,
            DepreciationMethod = AssetDepreciationMethod.StraightLine,
            DefaultUsefulLifeYears = 5,
            ResidualValuePercentage = 10m,
            AssetAccountId = assetAccount.Id,
            DisposalAccountId = counterAccount.Id
        };
        context.AssetGroups.Add(group);
        await context.SaveChangesAsync();
        return (group.Id, counterAccount.Id);
    }

    private static Task RunAsUserWithCountsAsync(string login) =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            login,
            PermissionCodes.AssetCountsPrepare,
            PermissionCodes.AssetCountsSubmit,
            PermissionCodes.AssetCountsApprove,
            PermissionCodes.AssetCountsReview,
            PermissionCodes.AssetCountsExecute);

    private static Task RunAsUserWithRegistrationsAsync(string login) =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            login,
            PermissionCodes.AssetRegistrationsPrepare,
            PermissionCodes.AssetRegistrationsSubmit,
            PermissionCodes.AssetRegistrationsApprove,
            PermissionCodes.AssetRegistrationsExecute);
}
