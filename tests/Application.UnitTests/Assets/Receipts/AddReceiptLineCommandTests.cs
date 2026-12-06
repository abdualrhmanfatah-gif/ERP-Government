using ERP_Government.Application.Assets.Receipts.Commands.AddReceiptLine;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Procurement.Entities;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Receipts;

/// <summary>
/// FR-025, FR-026, FR-027, FR-028, FR-029: one physical unit per line, bound to
/// exactly one source — a stock issue or a purchase-order line, never both.
/// </summary>
[TestFixture]
public class AddReceiptLineCommandTests
{
    private AddReceiptLineCommandHandler _handler = null!;
    private Mock<IApplicationDbContext> _contextMock = null!;

    [SetUp]
    public void SetUp()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _handler = new AddReceiptLineCommandHandler(_contextMock.Object);
    }

    private void SetupHeader(
        AssetReceiptSource sourceType = AssetReceiptSource.InventoryIssue,
        int? sourcePurchaseOrderId = null,
        AssetOperationStatus status = AssetOperationStatus.Draft)
    {
        _contextMock.Setup(c => c.AssetReceipts).Returns(
            new[] { new AssetReceipt { AssetOperationId = 1, SourceType = sourceType, SourcePurchaseOrderId = sourcePurchaseOrderId } }
                .AsQueryable().BuildMockForAsync().Object);

        // FR-013/FR-022: the draft gate reads the operation's status before the
        // line-admission rules run.
        _contextMock.Setup(c => c.AssetOperations).Returns(
            new[] { new AssetOperation { Id = 1, Status = status, OperationType = AssetOperationType.Receipt } }
                .AsQueryable().BuildMockForAsync().Object);
    }

    private void SetupItems(params Item[] items) =>
        _contextMock.Setup(c => c.Items).Returns(items.AsQueryable().BuildMockForAsync().Object);

    private void SetupLines(params AssetReceiptLine[] lines)
    {
        var mock = lines.AsQueryable().BuildMockForAsync();
        mock.Setup(m => m.Add(It.IsAny<AssetReceiptLine>()))
            .Callback<AssetReceiptLine>(l => l.Id = lines.Length > 0 ? lines.Max(x => x.Id) + 1 : 1);
        _contextMock.Setup(c => c.AssetReceiptLines).Returns(mock.Object);
    }

    private void SetupStockTransactions(params StockTransaction[] transactions) =>
        _contextMock.Setup(c => c.StockTransactions)
            .Returns(transactions.AsQueryable().BuildMockForAsync().Object);

    private void SetupPurchaseOrderDetails(params PurchaseOrderDetail[] details) =>
        _contextMock.Setup(c => c.PurchaseOrderDetails)
            .Returns(details.AsQueryable().BuildMockForAsync().Object);

    private void SetupSave() =>
        _contextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

    private static StockTransaction AssetDirectedIssue(int id, int itemId, bool reversed = false) => new()
    {
        Id = id,
        ItemId = itemId,
        TransactionNumber = $"STX-{id}",
        ReferenceType = "AssetReceipt",
        IsReversed = reversed
    };

    private static AddReceiptLineCommand Command(int? stockTransactionId, int? purchaseOrderDetailId) =>
        new(
            AssetOperationId: 1,
            SourceStockTransactionId: stockTransactionId,
            SourcePurchaseOrderDetailId: purchaseOrderDetailId,
            Description: "Desktop PC",
            SerialNumber: null,
            Notes: null);

    [Test]
    public async Task Handle_NoSource_ReturnsReceiptLineSourceRequired()
    {
        SetupHeader();
        SetupLines();
        SetupSave();

        var result = await _handler.Handle(Command(null, null), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptLineSourceRequired);
    }

    [Test]
    public async Task Handle_BothSources_ReturnsReceiptLineSourceConflicted()
    {
        SetupHeader(sourceType: AssetReceiptSource.InventoryIssue);
        SetupLines();
        SetupStockTransactions(AssetDirectedIssue(10, 5));
        SetupPurchaseOrderDetails(new PurchaseOrderDetail { Id = 20, PurchaseOrderId = 7, ItemId = 5 });
        SetupSave();

        var result = await _handler.Handle(Command(10, 20), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptLineSourceConflicted);
    }

    [Test]
    public async Task Handle_SubmittedOperation_ReturnsOperationContentLocked()
    {
        // FR-013/FR-022: content is a Draft-only action; a submitted copy is
        // corrected through its return-for-correction cycle, never in place.
        SetupHeader(status: AssetOperationStatus.Submitted);
        SetupLines();
        SetupStockTransactions(AssetDirectedIssue(10, 5));
        SetupSave();

        var result = await _handler.Handle(Command(10, null), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationContentLocked);
        _contextMock.Verify(c => c.AssetReceiptLines.Add(It.IsAny<AssetReceiptLine>()), Times.Never);
    }

    [Test]
    public async Task Handle_UnknownStockTransaction_ReturnsReceiptSourceInvalid()
    {
        SetupHeader();
        SetupLines();
        SetupStockTransactions();
        SetupSave();

        var result = await _handler.Handle(Command(999, null), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptSourceInvalid);
    }

    [Test]
    public async Task Handle_ReversedStockTransaction_ReturnsReceiptSourceReversed()
    {
        SetupHeader();
        SetupLines();
        SetupStockTransactions(AssetDirectedIssue(10, 5, reversed: true));
        SetupSave();

        var result = await _handler.Handle(Command(10, null), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptSourceReversed);
    }

    [Test]
    public async Task Handle_NonAssetDirectedStockTransaction_ReturnsReceiptSourceNotAssetDirected()
    {
        SetupHeader();
        SetupLines();
        SetupStockTransactions(new StockTransaction { Id = 10, ItemId = 5, ReferenceType = "MaintenanceIssue" });
        SetupSave();

        var result = await _handler.Handle(Command(10, null), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptSourceNotAssetDirected);
    }

    [Test]
    public async Task Handle_DirectAcquisitionDetailUnderAnotherOrder_ReturnsReceiptSourceInvalid()
    {
        SetupHeader(sourceType: AssetReceiptSource.DirectAcquisition, sourcePurchaseOrderId: 7);
        SetupLines();
        SetupPurchaseOrderDetails(new PurchaseOrderDetail { Id = 20, PurchaseOrderId = 8, ItemId = 5 });
        SetupSave();

        var result = await _handler.Handle(Command(null, 20), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptSourceInvalid);
    }

    [Test]
    public async Task Handle_DirectAcquisitionOfNonStockManagedItem_IsAccepted()
    {
        SetupHeader(sourceType: AssetReceiptSource.DirectAcquisition, sourcePurchaseOrderId: 7);
        SetupLines();
        SetupPurchaseOrderDetails(new PurchaseOrderDetail { Id = 20, PurchaseOrderId = 7, ItemId = 5 });
        SetupItems(new Item { Id = 5, IsStockManaged = false });
        SetupSave();

        var result = await _handler.Handle(Command(null, 20), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_DirectAcquisitionOfStockManagedItem_ReturnsItemIsStockManaged()
    {
        // FR-035b at admission time too: the stock chain and the asset chain cannot
        // fork at the point the line is created.
        SetupHeader(sourceType: AssetReceiptSource.DirectAcquisition, sourcePurchaseOrderId: 7);
        SetupLines();
        SetupPurchaseOrderDetails(new PurchaseOrderDetail { Id = 20, PurchaseOrderId = 7, ItemId = 5 });
        SetupItems(new Item { Id = 5, IsStockManaged = true });
        SetupSave();

        var result = await _handler.Handle(Command(null, 20), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ItemIsStockManaged);
    }

    [Test]
    public async Task Handle_ValidInventoryIssue_AddsOneLineWithNoQuantityColumn()
    {
        SetupHeader();
        SetupLines();
        SetupStockTransactions(AssetDirectedIssue(10, 5));
        SetupSave();

        var result = await _handler.Handle(Command(10, null), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        _contextMock.Verify(c => c.AssetReceiptLines.Add(It.Is<AssetReceiptLine>(l =>
            l.AssetOperationId == 1
            && l.SourceStockTransactionId == 10
            && l.SourcePurchaseOrderDetailId == null
            && l.InspectionStatus == AssetInspectionStatus.PendingInspection)), Times.Once);
    }

    [Test]
    public async Task Handle_SecondLine_ContinuesLineNumberSequence()
    {
        SetupHeader();
        SetupLines(new AssetReceiptLine { Id = 1, AssetOperationId = 1, LineNumber = 1 });
        SetupStockTransactions(AssetDirectedIssue(10, 5), AssetDirectedIssue(11, 5));
        SetupSave();

        var result = await _handler.Handle(Command(11, null), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        _contextMock.Verify(c => c.AssetReceiptLines.Add(It.Is<AssetReceiptLine>(l => l.LineNumber == 2)), Times.Once);
    }

    [Test]
    public async Task Handle_ManyLinesForOneSource_AreAllAccepted()
    {
        // FR-029: one source may feed many lines; the cap is FR-030's job at execution.
        SetupHeader();
        SetupLines();
        SetupStockTransactions(AssetDirectedIssue(10, 5));
        SetupSave();

        for (var i = 0; i < 3; i++)
        {
            var result = await _handler.Handle(Command(10, null), CancellationToken.None);
            result.Succeeded.ShouldBeTrue();
        }

        _contextMock.Verify(c => c.AssetReceiptLines.Add(It.IsAny<AssetReceiptLine>()), Times.Exactly(3));
    }
}
