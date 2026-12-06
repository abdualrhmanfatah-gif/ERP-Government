using ERP_Government.Application.Assets.Assets.Queries.GetAssetHistory;
using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.ReverseOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Transfers.Commands.CreateTransfer;
using ERP_Government.Application.Assets.Transfers.Commands.ExecuteTransfer;
using ERP_Government.Application.Assets.Transfers.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;

namespace ERP_Government.Application.FunctionalTests.Assets.Operations;

/// <summary>
/// T157 / FR-022a, FR-101, FR-102: one complete reversal displaces a completed
/// transfer — a new document pointing back at the original, the original marked
/// <c>Reversed</c>, no second reversal allowed, and the history telling both
/// sides of the story.
/// </summary>
[TestFixture]
public class ReversalTests : TestBase
{
    private const string PreparerLogin = "assets.reversal.preparer@local";
    private const string ApproverLogin = "assets.reversal.approver@local";
    private const string ReverserLogin = "assets.reversal.reverser@local";

    private static readonly DateOnly OperationDate = new(2025, 1, 15);

    private int _sourceLocationId;
    private int _targetLocationId;
    private int _assetGroupId;
    private int _assetId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();
        AssetTestFixtures.ResetPreparedUsers();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await AssetTestFixtures.EnsureAssetSequenceAsync();
        await SeedOpenFiscalYearAsync();

        _sourceLocationId = await AssetTestFixtures.CreateLocationAsync("LOC-RVS-SRC");
        _targetLocationId = await AssetTestFixtures.CreateLocationAsync("LOC-RVS-DST");
        _assetGroupId = await AssetTestFixtures.CreateAssetGroupAsync("GRP-RVS");

        _assetId = await AddAssetAsync("AST-RVS-001");
    }

    [Test]
    public async Task One_reversal_displaces_a_completed_transfer_and_refuses_a_second()
    {
        var transferOperationId = await ExecuteTransferAsync();

        var operation = await TestApp.FindAsync<AssetOperation>(transferOperationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Completed);

        await RunAsUserAsync(ReverserLogin,
            PermissionCodes.AssetTransfersPrepare,
            PermissionCodes.AssetTransfersApprove,
            PermissionCodes.AssetTransfersExecute,
            PermissionCodes.AssetTransfersReverse);
        var reversed = await TestApp.SendAsync(new ReverseOperationCommand(
            transferOperationId,
            operation.RowVersion,
            OperationDate,
            "خطأ في تحديد الموقع المستلم"));
        reversed.Succeeded.ShouldBeTrue($"{reversed.Code}: {string.Join(", ", reversed.Errors)}");

        // FR-101: the reversal is its own document pointing back at the original.
        var reversal = (await TestApp.WhereAsync<AssetOperation>(
            o => o.ReversalOfOperationId == transferOperationId)).Single();
        reversal.OperationType.ShouldBe(AssetOperationType.Transfer);
        reversal.Status.ShouldBe(AssetOperationStatus.Completed,
            "المقلوب غير مالي؛ العكس لا ينتظر قيدًا محاسبيًا");
        reversal.OperationDate.ShouldBe(OperationDate,
            "العكس مؤرّخ بنفس تاريخ سريانه، لا بتاريخ الأصل المقلوب");
        reversal.Reason.ShouldBe("خطأ في تحديد الموقع المستلم");
        reversal.Notes.ShouldBe(operation.Notes);

        // The original is displaced in the same save (FR-102), and the reversed
        // transfer's custody is restored (FR-022a).
        operation = await TestApp.FindAsync<AssetOperation>(transferOperationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Reversed);

        // One complete reversal per original (FR-022a).
        var again = await TestApp.SendAsync(new ReverseOperationCommand(
            transferOperationId,
            operation.RowVersion,
            OperationDate,
            "محاولة عكس ثانية"));
        again.Succeeded.ShouldBeFalse();
        again.Code.ShouldBe(ErrorCodes.Assets.OperationAlreadyReversed);

        // And a reversal never points anywhere itself.
        var tryingToReverseTheReversal = await TestApp.SendAsync(new ReverseOperationCommand(
            reversal.Id,
            reversal.RowVersion,
            OperationDate,
            "محاولة عكس العكس"));
        tryingToReverseTheReversal.Succeeded.ShouldBeFalse();
        tryingToReverseTheReversal.Code.ShouldBe(ErrorCodes.Assets.CannotReverseReversal);

        // FR-110: the history carries both sides of the story.
        var history = await TestApp.SendAsync(new GetAssetHistoryQuery(_assetId));
        history.Succeeded.ShouldBeTrue($"{history.Code}: {string.Join(", ", history.Errors)}");
        history.Value!.Count.ShouldBe(2);
        var originalEntry = history.Value.Single(e => !e.IsReversal);
        var reversalEntry = history.Value.Single(e => e.IsReversal);
        originalEntry.AssetOperationId.ShouldBe(transferOperationId);
        originalEntry.Status.ShouldBe(AssetOperationStatus.Reversed);
        reversalEntry.ReversalOfOperationId.ShouldBe(transferOperationId);
        reversalEntry.Status.ShouldBe(AssetOperationStatus.Completed);
        reversalEntry.Reason.ShouldBe("خطأ في تحديد الموقع المستلم");
    }

    [Test]
    public async Task A_non_completed_operation_refuses_the_reversal()
    {
        await RunAsUserAsync(PreparerLogin,
            PermissionCodes.AssetTransfersPrepare,
            PermissionCodes.AssetTransfersSubmit);
        var created = await TestApp.SendAsync(new CreateTransferCommand(
            [
                new TransferLineInput(_assetId, ToLocation: TransferTarget.Set(_targetLocationId)),
            ],
            OperationDate: OperationDate,
            Reason: "نقل قبل الاعتماد",
            Notes: "مستند اختبار العكس غير المكتمل"));
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        var operationId = created.Value!.AssetOperationId;

        var draft = await TestApp.FindAsync<AssetOperation>(operationId);
        draft.ShouldNotBeNull();
        draft!.Status.ShouldBe(AssetOperationStatus.Draft);

        await RunAsUserAsync(ReverserLogin,
            PermissionCodes.AssetTransfersPrepare,
            PermissionCodes.AssetTransfersApprove,
            PermissionCodes.AssetTransfersExecute,
            PermissionCodes.AssetTransfersReverse);
        var reversed = await TestApp.SendAsync(new ReverseOperationCommand(
            operationId,
            draft.RowVersion,
            OperationDate,
            "محاولة عكس مسودة"));
        reversed.Succeeded.ShouldBeFalse();
        reversed.Code.ShouldBe(ErrorCodes.Assets.ReversalNotAllowed);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>The full transfer walk to a completed document.</summary>
    private async Task<int> ExecuteTransferAsync()
    {
        await RunAsUserAsync(PreparerLogin,
            PermissionCodes.AssetTransfersPrepare,
            PermissionCodes.AssetTransfersSubmit);
        var created = await TestApp.SendAsync(new CreateTransferCommand(
            [
                new TransferLineInput(_assetId, ToLocation: TransferTarget.Set(_targetLocationId)),
            ],
            OperationDate: OperationDate,
            Reason: "نقل أصل اختبار العكس",
            Notes: "مستند اختبار العكس"));
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        var operationId = created.Value!.AssetOperationId;

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var submit = await TestApp.SendAsync(new SubmitOperationCommand(operationId, operation!.RowVersion));
        submit.Succeeded.ShouldBeTrue($"{submit.Code}: {string.Join(", ", submit.Errors)}");

        await RunAsUserAsync(ApproverLogin,
            PermissionCodes.AssetTransfersPrepare,
            PermissionCodes.AssetTransfersApprove,
            PermissionCodes.AssetTransfersExecute);
        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var approve = await TestApp.SendAsync(new ApproveOperationCommand(
            operationId, operation!.RowVersion, Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue($"{approve.Code}: {string.Join(", ", approve.Errors)}");

        var execute = await TestApp.SendAsync(new ExecuteTransferCommand(operationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        // The custody moved (FR-052); the reversal changes nothing about it.
        var card = await TestApp.FindAsync<Asset>(_assetId);
        card.ShouldNotBeNull();
        card!.LocationId.ShouldBe(_targetLocationId);

        return operationId;
    }

    private async Task<int> AddAssetAsync(string code)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            AssetGroupId = _assetGroupId,
            Status = AssetAssetStatus.Active,
            IsActive = true,
            LocationId = _sourceLocationId,
            Condition = AssetCondition.Serviceable
        };
        await TestApp.AddAsync(asset);
        return asset.Id;
    }

    private static async Task SeedOpenFiscalYearAsync()
    {
        // A completed transfer dated in an open January keeps the reversal guard
        // silent: the fixture seeds the period the reversal binds to (R13 — the
        // reversal resolves its own fiscal period from its effective date).
        var year = new FiscalYear
        {
            Name = "سنة اختبار العكس",
            YearNumber = 2025,
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 12, 31),
            Status = FiscalYearStatus.Open,
            IsActive = true
        };
        await TestApp.AddAsync(year);

        await TestApp.AddAsync(new FiscalPeriod
        {
            FiscalYearId = year.Id,
            PeriodNumber = 1,
            Name = "2025-01",
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 1, 31),
            IsActive = true
        });
    }

    private static Task RunAsUserAsync(string login, params string[] permissions) =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(login, permissions);
}
