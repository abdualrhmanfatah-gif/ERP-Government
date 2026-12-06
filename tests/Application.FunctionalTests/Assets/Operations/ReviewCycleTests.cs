using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.ReturnOperationForCorrection;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Receipts.Commands.AddReceiptLine;
using ERP_Government.Application.Assets.Receipts.Commands.CreateReceipt;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Assets.Operations;

/// <summary>
/// FR-013b: a return puts the document back in review from the start — a resubmission
/// opens a *new* approval cycle under the same identifier, the permanent record keeps
/// every cycle that came before it, and a decision recorded in an earlier cycle never
/// approves the version that follows it.
/// </summary>
[TestFixture]
public class ReviewCycleTests : TestBase
{
    private int _locationId;
    private int _employeeId;
    private int _stockTransactionId;
    private int _approverId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();

        _locationId = await AssetTestFixtures.CreateLocationAsync("LOC-REV-01");
        var unitId = await AssetTestFixtures.CreateUnitAsync("UN-REV-01");
        var warehouseId = await AssetTestFixtures.CreateWarehouseAsync("WH-REV-01");
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-REV-01", unitId, isStockManaged: true);
        _stockTransactionId = await AssetTestFixtures.CreateAssetDirectedStockTransactionAsync(
            itemId, unitId, warehouseId, _locationId, quantity: 1m);
        _employeeId = await AssetTestFixtures.CreateReceiverAsync("EMP-REV-01");

        // The approver is created first so the preparer — who drives both submissions
        // and the return in these tests — is the current user when each test starts.
        _approverId = await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.review.approver@local",
            PermissionCodes.AssetReceiptsApprove);

        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.review.preparer@local",
            PermissionCodes.AssetReceiptsPrepare,
            PermissionCodes.AssetReceiptsSubmit,
            PermissionCodes.AssetReceiptsReturnForCorrection);
    }

    [Test]
    public async Task Resubmission_AfterAReturn_StartsAFreshApprovalCycleOnTheSameDocument()
    {
        var operationId = await CreateReceiptWithLineAsync();
        var operationNumber = (await OperationOfAsync(operationId)).OperationNumber;

        // Cycle 1: submission, then a reviewer's return for correction.
        var firstSubmit = await TestApp.SendAsync(new SubmitOperationCommand(
            operationId, await RowVersionOfAsync(operationId)));
        firstSubmit.Succeeded.ShouldBeTrue();

        var returned = await TestApp.SendAsync(new ReturnOperationForCorrectionCommand(
            operationId, await RowVersionOfAsync(operationId), "مستند الاستلام ناقص"));
        returned.Succeeded.ShouldBeTrue();

        // Cycle 2: the same document, edited, is sent again.
        var secondSubmit = await TestApp.SendAsync(new SubmitOperationCommand(
            operationId, await RowVersionOfAsync(operationId)));
        secondSubmit.Succeeded.ShouldBeTrue();

        var operation = await OperationOfAsync(operationId);
        operation.Status.ShouldBe(AssetOperationStatus.Submitted);
        operation.Id.ShouldBe(operationId, "a resubmission is not a new document (FR-013b)");
        operation.OperationNumber.ShouldBe(operationNumber);
        operation.ApprovedById.ShouldBeNull();
        operation.ApprovedAt.ShouldBeNull();

        var history = await TestApp.WhereAsync<ApprovalHistory>(
            h => h.DocumentType == "AssetOperation" && h.DocumentId == operationId);

        history.Count.ShouldBe(3, "both cycles are kept; nothing is overwritten (FR-013b)");
        var ordered = history.OrderBy(h => h.Id).ToList();
        ordered[0].Action.ShouldBe(ApprovalAction.Submit);
        ordered[1].Action.ShouldBe(ApprovalAction.Return);
        ordered[1].Reason.ShouldBe("مستند الاستلام ناقص");
        ordered[2].Action.ShouldBe(ApprovalAction.Submit);
        ordered[2].ApprovalStep.ShouldBeGreaterThan(
            ordered[0].ApprovalStep, "the second submission opens its own cycle (FR-013b)");
    }

    [Test]
    public async Task AnApprovalFromAnEarlierCycle_DoesNotApproveTheResubmittedVersion()
    {
        var operationId = await CreateReceiptWithLineAsync();

        var firstSubmit = await TestApp.SendAsync(new SubmitOperationCommand(
            operationId, await RowVersionOfAsync(operationId)));
        firstSubmit.Succeeded.ShouldBeTrue();

        // The state machine offers no path from Approved back to Draft, so an approval
        // sitting in the record of an earlier cycle is arranged directly — which is
        // exactly the point: history records what was decided, it never decides what
        // the document is now.
        await TestApp.AddAsync(new ApprovalHistory
        {
            DocumentType = "AssetOperation",
            DocumentId = operationId,
            ApprovalStep = 1,
            Action = ApprovalAction.Approve,
            ApproverUserId = _approverId,
            RequiredRole = PermissionCodes.AssetReceiptsApprove,
            Decision = "Approved",
            DecisionAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            EvaluationSnapshot = "[{\"Sequence\":1,\"RequiredRole\":\"AssetReceipts.Approve\"}]"
        });

        var returned = await TestApp.SendAsync(new ReturnOperationForCorrectionCommand(
            operationId, await RowVersionOfAsync(operationId), "أُعيدت للتعديل"));
        returned.Succeeded.ShouldBeTrue();

        var resubmitted = await TestApp.SendAsync(new SubmitOperationCommand(
            operationId, await RowVersionOfAsync(operationId)));
        resubmitted.Succeeded.ShouldBeTrue();

        var operation = await OperationOfAsync(operationId);
        operation.Status.ShouldBe(
            AssetOperationStatus.Submitted,
            "the approval of the earlier cycle does not carry over (FR-013b)");
        operation.ApprovedById.ShouldBeNull();
        operation.ApprovedAt.ShouldBeNull();

        // The cycle has to be completed again, by an authorised approver making a new
        // decision on the version now under review.
        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.review.second.approver@local",
            PermissionCodes.AssetReceiptsApprove);

        var approve = await TestApp.SendAsync(new ApproveOperationCommand(
            operationId, await RowVersionOfAsync(operationId), Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue();

        operation = await OperationOfAsync(operationId);
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.ApprovedById.ShouldBe(TestApp.GetUserId());
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private async Task<int> CreateReceiptWithLineAsync()
    {
        var create = await TestApp.SendAsync(new CreateReceiptCommand(
            DateOnly.FromDateTime(DateTime.UtcNow),
            AssetReceiptSource.InventoryIssue,
            _locationId,
            _employeeId,
            SourcePurchaseOrderId: null,
            SourcePartyId: null,
            HandoverReference: null,
            Notes: "دورة مراجعة أمر الأصل"));
        create.Succeeded.ShouldBeTrue();

        var addLine = await TestApp.SendAsync(new AddReceiptLineCommand(
            create.Value,
            SourceStockTransactionId: _stockTransactionId,
            SourcePurchaseOrderDetailId: null,
            Description: "وحدة مستلمة بدورة المراجعة",
            SerialNumber: "SN-REV-01",
            Notes: null));
        addLine.Succeeded.ShouldBeTrue();

        return create.Value;
    }

    private static async Task<AssetOperation> OperationOfAsync(int operationId)
    {
        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        return operation!;
    }

    private static async Task<byte[]> RowVersionOfAsync(int operationId) =>
        (await OperationOfAsync(operationId)).RowVersion;
}
