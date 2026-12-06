using ERP_Government.Application.Assets.Receipts.Commands.AddReceiptLine;
using ERP_Government.Application.Assets.Receipts.Commands.CreateReceipt;
using ERP_Government.Application.Assets.Receipts.Commands.ExecuteReceipt;
using ERP_Government.Application.Assets.Receipts.Commands.RecordInspection;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Procurement.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Assets.Receipts;

/// <summary>
/// FR-025…FR-035: the two receipt paths, the inspection outcomes, and the quantity cap.
/// </summary>
[TestFixture]
public class ReceiptTests : TestBase
{
    private int _locationId;
    private int _employeeId;
    private int _assetGroupId;
    private int _unitId;
    private int _warehouseId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await AssetTestFixtures.EnsureAssetSequenceAsync();

        _locationId = await AssetTestFixtures.CreateLocationAsync("LOC-RCPT-01");
        _assetGroupId = await AssetTestFixtures.CreateAssetGroupAsync("AG-RCPT-01");
        _unitId = await AssetTestFixtures.CreateUnitAsync("UN-RCPT-01");
        _warehouseId = await AssetTestFixtures.CreateWarehouseAsync("WH-RCPT-01");
        _employeeId = await AssetTestFixtures.CreateReceiverAsync("EMP-RCPT-01");

        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.receipts.preparer@local",
            PermissionCodes.AssetReceiptsPrepare,
            PermissionCodes.AssetReceiptsInspect,
            PermissionCodes.AssetReceiptsExecute);
    }

    [Test]
    public async Task StockIssue_ForStockManagedItem_CreatesExactlyOneAssetBoundToTheSource()
    {
        var unitId = _unitId;
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-STK-01", unitId, isStockManaged: true);
        var stockTransactionId = await AssetTestFixtures.CreateAssetDirectedStockTransactionAsync(
            itemId, unitId, _warehouseId, _locationId, quantity: 1m);

        var assetsBefore = await TestApp.CountAsync<Asset>();
        var stockTransactionsBefore = await TestApp.CountAsync<StockTransaction>();
        var goodsReceiptNotesBefore = await TestApp.CountAsync<GoodsReceiptNote>();

        var operationId = await CreateReceiptAsync(AssetReceiptSource.InventoryIssue, SourcePurchaseOrderId: null);

        var line = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId, stockTransactionId, null, "وحدة طابعة مستلمة", "SN-STK-01", null));
        line.Succeeded.ShouldBeTrue();

        var inspect = await TestApp.SendAsync(new RecordInspectionCommand(
            line.Value, IsAccepted: true, Condition: AssetCondition.Serviceable, RejectionReason: null, Notes: null));
        inspect.Succeeded.ShouldBeTrue();

        var execute = await TestApp.SendAsync(new ExecuteReceiptCommand(operationId, _assetGroupId));
        execute.Succeeded.ShouldBeTrue();

        var cards = await TestApp.WhereAsync<Asset>(a => a.ItemId == itemId);
        cards.Count.ShouldBe(1);
        var card = cards[0];
        card.ItemId.ShouldBe(itemId, "the item is inferred from the source and frozen onto the card (FR-031)");
        card.AssetGroupId.ShouldBe(_assetGroupId);
        card.LocationId.ShouldBe(_locationId);

        var receiptLine = await TestApp.FindAsync<AssetReceiptLine>(line.Value);
        receiptLine.ShouldNotBeNull();
        receiptLine!.AssetId.ShouldBe(card.Id);

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation!.Status.ShouldBe(AssetOperationStatus.Completed);

        // The asset receipt moves no stock itself: the source issue already exists and
        // no new movement or goods receipt is produced by recognition (FR-031).
        (await TestApp.CountAsync<Asset>()).ShouldBe(assetsBefore + 1);
        (await TestApp.CountAsync<StockTransaction>()).ShouldBe(stockTransactionsBefore);
        (await TestApp.CountAsync<GoodsReceiptNote>()).ShouldBe(goodsReceiptNotesBefore);
    }

    [Test]
    public async Task DirectAcquisition_ForBuilding_CreatesAssetWithoutStockMovement()
    {
        var unitId = _unitId;
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-BLD-01", unitId, isStockManaged: false);
        var (purchaseOrderId, purchaseOrderDetailId) = await AssetTestFixtures.CreatePurchaseOrderAsync(
            itemId, unitId, quantity: 1m);

        var assetsBefore = await TestApp.CountAsync<Asset>();
        var stockTransactionsBefore = await TestApp.CountAsync<StockTransaction>();
        var goodsReceiptNotesBefore = await TestApp.CountAsync<GoodsReceiptNote>();

        var operationId = await CreateReceiptAsync(
            AssetReceiptSource.DirectAcquisition, SourcePurchaseOrderId: purchaseOrderId);

        var line = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId, null, purchaseOrderDetailId, "مبنى مستلم بالاكتساب المباشر", null, null));
        line.Succeeded.ShouldBeTrue();

        var inspect = await TestApp.SendAsync(new RecordInspectionCommand(
            line.Value, IsAccepted: true, Condition: AssetCondition.Serviceable, RejectionReason: null, Notes: null));
        inspect.Succeeded.ShouldBeTrue();

        var execute = await TestApp.SendAsync(new ExecuteReceiptCommand(operationId, _assetGroupId));
        execute.Succeeded.ShouldBeTrue();

        var cards = await TestApp.WhereAsync<Asset>(a => a.ItemId == itemId);
        cards.Count.ShouldBe(1);

        var receiptLine = await TestApp.FindAsync<AssetReceiptLine>(line.Value);
        receiptLine!.AssetId.ShouldBe(cards[0].Id);

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation!.Status.ShouldBe(AssetOperationStatus.Completed);

        // quickstart 2: a direct acquisition produces the card and nothing else — no
        // stock movement and no goods receipt note exist for it.
        (await TestApp.CountAsync<StockTransaction>()).ShouldBe(stockTransactionsBefore);
        (await TestApp.CountAsync<GoodsReceiptNote>()).ShouldBe(goodsReceiptNotesBefore);
        (await TestApp.CountAsync<Asset>()).ShouldBe(assetsBefore + 1);
    }

    [Test]
    public async Task StockIssue_ForNonStockManagedItem_IsRejected()
    {
        var unitId = _unitId;
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-NSTK-01", unitId, isStockManaged: false);
        var stockTransactionId = await AssetTestFixtures.CreateAssetDirectedStockTransactionAsync(
            itemId, unitId, _warehouseId, _locationId, quantity: 1m);

        var operationId = await CreateReceiptAsync(AssetReceiptSource.InventoryIssue, SourcePurchaseOrderId: null);

        var line = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId, stockTransactionId, null, "وحدة غير مخزنية", null, null));
        line.Succeeded.ShouldBeFalse();
        line.Code.ShouldBe("Assets.ItemIsStockManaged");
    }

    [Test]
    public async Task RejectedLine_ProducesNoCard_WhileTheAcceptedLineDoes()
    {
        var unitId = _unitId;
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-INS-01", unitId, isStockManaged: true);
        var stockTransactionId = await AssetTestFixtures.CreateAssetDirectedStockTransactionAsync(
            itemId, unitId, _warehouseId, _locationId, quantity: 2m);

        var assetsBefore = await TestApp.CountAsync<Asset>();

        var operationId = await CreateReceiptAsync(AssetReceiptSource.InventoryIssue, SourcePurchaseOrderId: null);

        var acceptedLine = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId, stockTransactionId, null, "وحدة سليمة", "SN-INS-01", null));
        var rejectedLine = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId, stockTransactionId, null, "وحدة تالفة", "SN-INS-02", null));

        // FR-036a: a rejection must state its reason.
        var reasonless = await TestApp.SendAsync(new RecordInspectionCommand(
            rejectedLine.Value, IsAccepted: false, Condition: null, RejectionReason: null, Notes: null));
        reasonless.Succeeded.ShouldBeFalse();
        reasonless.Code.ShouldBe("Assets.InspectionRejectionReasonRequired");

        var accept = await TestApp.SendAsync(new RecordInspectionCommand(
            acceptedLine.Value, IsAccepted: true, Condition: AssetCondition.Serviceable, RejectionReason: null, Notes: null));
        accept.Succeeded.ShouldBeTrue();

        var reject = await TestApp.SendAsync(new RecordInspectionCommand(
            rejectedLine.Value, IsAccepted: false, Condition: null, RejectionReason: "لكمة مكسورة", Notes: null));
        reject.Succeeded.ShouldBeTrue();

        var execute = await TestApp.SendAsync(new ExecuteReceiptCommand(operationId, _assetGroupId));
        execute.Succeeded.ShouldBeTrue();

        // FR-032: exactly one card for the accepted line, none for the rejected one.
        var cards = await TestApp.WhereAsync<Asset>(a => a.ItemId == itemId);
        cards.Count.ShouldBe(1);

        var accepted = await TestApp.FindAsync<AssetReceiptLine>(acceptedLine.Value);
        accepted!.AssetId.ShouldBe(cards[0].Id);

        var rejected = await TestApp.FindAsync<AssetReceiptLine>(rejectedLine.Value);
        rejected!.AssetId.ShouldBeNull();
        rejected.RejectionReason.ShouldBe("لكمة مكسورة");

        (await TestApp.CountAsync<Asset>()).ShouldBe(assetsBefore + 1);

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation!.Status.ShouldBe(AssetOperationStatus.Completed);
    }

    [Test]
    public async Task AcceptedLines_CannotExceedTheIssuableQuantityOfTheirSource()
    {
        var unitId = _unitId;
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-CAP-01", unitId, isStockManaged: true);
        var stockTransactionId = await AssetTestFixtures.CreateAssetDirectedStockTransactionAsync(
            itemId, unitId, _warehouseId, _locationId, quantity: 1m);

        var assetsBefore = await TestApp.CountAsync<Asset>();

        var operationId = await CreateReceiptAsync(AssetReceiptSource.InventoryIssue, SourcePurchaseOrderId: null);

        var first = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId, stockTransactionId, null, "الوحدة الأولى", "SN-CAP-01", null));
        first.Succeeded.ShouldBeTrue();
        var second = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId, stockTransactionId, null, "الوحدة الثانية", "SN-CAP-02", null));
        second.Succeeded.ShouldBeTrue();

        foreach (var lineId in new[] { first.Value, second.Value })
        {
            var inspect = await TestApp.SendAsync(new RecordInspectionCommand(
                lineId, IsAccepted: true, Condition: AssetCondition.Serviceable, RejectionReason: null, Notes: null));
            inspect.Succeeded.ShouldBeTrue();
        }

        // FR-030: two accepted lines citing a source issuable for one unit.
        var execute = await TestApp.SendAsync(new ExecuteReceiptCommand(operationId, _assetGroupId));
        execute.Succeeded.ShouldBeFalse();
        execute.Code.ShouldBe("Assets.ReceiptQuantityExceeded");

        (await TestApp.CountAsync<Asset>()).ShouldBe(assetsBefore);

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation!.Status.ShouldNotBe(AssetOperationStatus.Completed);
    }

    private async Task<int> CreateReceiptAsync(AssetReceiptSource sourceType, int? SourcePurchaseOrderId)
    {
        var create = await TestApp.SendAsync(new CreateReceiptCommand(
            DateOnly.FromDateTime(DateTime.UtcNow),
            sourceType,
            _locationId,
            _employeeId,
            SourcePurchaseOrderId,
            SourcePartyId: null,
            HandoverReference: null,
            Notes: null));

        create.Succeeded.ShouldBeTrue();
        return create.Value;
    }
}
