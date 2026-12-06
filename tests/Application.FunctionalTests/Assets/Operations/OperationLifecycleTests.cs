using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Receipts.Commands.AddReceiptLine;
using ERP_Government.Application.Assets.Receipts.Commands.CreateReceipt;
using ERP_Government.Application.Assets.Receipts.Commands.ExecuteReceipt;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Assets.Operations;

/// <summary>
/// FR-011, FR-012, FR-013, FR-113: one receipt operation created, numbered,
/// submitted, approved by a second user, and executed against a real SQL Server.
/// </summary>
[TestFixture]
public class OperationLifecycleTests : TestBase
{
    private int _locationId;
    private int _employeeId;
    private int _assetGroupId;
    private int _stockTransactionId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        // The first number issued in this test must be exactly ASOP-000001 (FR-011),
        // and execution issues the card code, so both sequences are arranged here.
        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await AssetTestFixtures.EnsureAssetSequenceAsync();

        _locationId = await AssetTestFixtures.CreateLocationAsync("LOC-LIFE-01");
        _assetGroupId = await AssetTestFixtures.CreateAssetGroupAsync("AG-LIFE-01");

        var unitId = await AssetTestFixtures.CreateUnitAsync("UN-LIFE-01");
        var warehouseId = await AssetTestFixtures.CreateWarehouseAsync("WH-LIFE-01");
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-LIFE-01", unitId, isStockManaged: true);
        _stockTransactionId = await AssetTestFixtures.CreateAssetDirectedStockTransactionAsync(
            itemId, unitId, warehouseId, _locationId, quantity: 1m);

        _employeeId = await AssetTestFixtures.CreateReceiverAsync("EMP-LIFE-01");

        // The preparer signs in last so they are the current user when the test starts;
        // the second approver is created mid-test, once the SoD refusal has been shown.
        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.lifecycle.preparer@local",
            PermissionCodes.AssetReceiptsPrepare,
            PermissionCodes.AssetReceiptsSubmit,
            PermissionCodes.AssetReceiptsApprove);
    }

    [Test]
    public async Task Operation_IsCreatedNumberedSubmittedApprovedAndExecuted()
    {
        var create = await TestApp.SendAsync(new CreateReceiptCommand(
            DateOnly.FromDateTime(DateTime.UtcNow),
            AssetReceiptSource.InventoryIssue,
            _locationId,
            _employeeId,
            SourcePurchaseOrderId: null,
            SourcePartyId: null,
            HandoverReference: null,
            Notes: "دورة اختبار حياة أمر الأصل"));
        create.Succeeded.ShouldBeTrue();

        var operationId = create.Value;

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        operation!.OperationNumber.ShouldBe("ASOP-000001");
        operation.OperationType.ShouldBe(AssetOperationType.Receipt);
        operation.Status.ShouldBe(AssetOperationStatus.Draft);

        var addLine = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId,
            SourceStockTransactionId: _stockTransactionId,
            SourcePurchaseOrderDetailId: null,
            Description: "وحدة مستلمة بدورة الاختبار",
            SerialNumber: "SN-LIFE-01",
            Notes: null));
        addLine.Succeeded.ShouldBeTrue();

        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        var submit = await TestApp.SendAsync(new SubmitOperationCommand(operationId, operation!.RowVersion));
        submit.Succeeded.ShouldBeTrue();

        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation!.Status.ShouldBe(AssetOperationStatus.Submitted);

        // FR-113 / quickstart 20: the preparer holds the approve permission but still
        // may not approve the document they prepared in this cycle.
        var selfApprove = await TestApp.SendAsync(
            new ApproveOperationCommand(operationId, operation.RowVersion, Comments: null));
        selfApprove.Succeeded.ShouldBeFalse();
        selfApprove.Code.ShouldBe("Request.Forbidden");

        // A second authorised user approves: separation of duties (FR-013, FR-113).
        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.lifecycle.second.approver@local",
            PermissionCodes.AssetReceiptsApprove,
            PermissionCodes.AssetReceiptsExecute);

        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        var approve = await TestApp.SendAsync(
            new ApproveOperationCommand(operationId, operation!.RowVersion, Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue();

        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation!.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.ApprovedById.ShouldBe(TestApp.GetUserId());

        var execute = await TestApp.SendAsync(new ExecuteReceiptCommand(operationId, _assetGroupId));
        execute.Succeeded.ShouldBeTrue();

        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation!.Status.ShouldBe(AssetOperationStatus.Completed);
    }
}
