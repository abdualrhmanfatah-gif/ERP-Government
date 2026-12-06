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
/// FR-035a, FR-035b, FR-034: a non-stock-managed item (a building) may only be
/// received by direct acquisition. It has no inventory movement at all, so an
/// inventory issue is refused.
/// </summary>
[TestFixture]
public class ItemStockManagementTests
{
    private AddReceiptLineCommandHandler _handler = null!;
    private Mock<IApplicationDbContext> _contextMock = null!;

    [SetUp]
    public void SetUp()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _handler = new AddReceiptLineCommandHandler(_contextMock.Object);
        _contextMock.Setup(c => c.AssetReceiptLines).Returns(
            Array.Empty<AssetReceiptLine>().AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(c => c.AssetOperations).Returns(
            new[] { new AssetOperation { Id = 1, Status = AssetOperationStatus.Draft, OperationType = AssetOperationType.Receipt } }
                .AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
    }

    private void SetupHeader(AssetReceiptSource sourceType, int? purchaseOrderId = null) =>
        _contextMock.Setup(c => c.AssetReceipts).Returns(
            new[] { new AssetReceipt { AssetOperationId = 1, SourceType = sourceType, SourcePurchaseOrderId = purchaseOrderId } }
                .AsQueryable().BuildMockForAsync().Object);

    private void SetupItems(params Item[] items) =>
        _contextMock.Setup(c => c.Items).Returns(items.AsQueryable().BuildMockForAsync().Object);

    private void SetupStockTransactionFor(bool isStockManaged) =>
        _contextMock.Setup(c => c.StockTransactions).Returns(
            new[]
            {
                new StockTransaction
                {
                    Id = 10,
                    ItemId = 5,
                    ReferenceType = "AssetReceipt",
                    Item = new Item { Id = 5, IsStockManaged = isStockManaged }
                }
            }.AsQueryable().BuildMockForAsync().Object);

    /// <summary>
    /// The direct-acquisition route resolves the item through the purchase-order
    /// detail and refuses stock-managed items — the stock chain and the asset
    /// chain cannot fork (FR-035b).
    /// </summary>
    private void SetupPurchaseOrderDetail() =>
        _contextMock.Setup(c => c.PurchaseOrderDetails).Returns(
            new[]
            {
                new PurchaseOrderDetail
                {
                    Id = 20,
                    PurchaseOrderId = 7,
                    ItemId = 5,
                    UnitId = 1
                }
            }.AsQueryable().BuildMockForAsync().Object);

    private static AddReceiptLineCommand InventoryIssueCommand() => new(
        AssetOperationId: 1,
        SourceStockTransactionId: 10,
        SourcePurchaseOrderDetailId: null,
        Description: "Building",
        SerialNumber: null,
        Notes: null);

    private static AddReceiptLineCommand DirectAcquisitionCommand() => new(
        AssetOperationId: 1,
        SourceStockTransactionId: null,
        SourcePurchaseOrderDetailId: 20,
        Description: "Building",
        SerialNumber: null,
        Notes: null);

    [Test]
    public async Task Handle_InventoryIssueOfNonStockManagedItem_ReturnsItemIsStockManaged()
    {
        SetupHeader(AssetReceiptSource.InventoryIssue);
        SetupStockTransactionFor(isStockManaged: false);

        var result = await _handler.Handle(InventoryIssueCommand(), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ItemIsStockManaged);
    }

    [Test]
    public async Task Handle_InventoryIssueOfStockManagedItem_IsAccepted()
    {
        SetupHeader(AssetReceiptSource.InventoryIssue);
        SetupStockTransactionFor(isStockManaged: true);

        var result = await _handler.Handle(InventoryIssueCommand(), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_DirectAcquisitionOfNonStockManagedItem_IsAccepted()
    {
        // FR-034: the building path creates no GoodsReceiptNote and no StockTransaction.
        SetupHeader(AssetReceiptSource.DirectAcquisition, purchaseOrderId: 7);
        SetupPurchaseOrderDetail();
        SetupItems(new Item { Id = 5, IsStockManaged = false });

        var result = await _handler.Handle(DirectAcquisitionCommand(), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_DirectAcquisitionOfStockManagedItem_ReturnsItemIsStockManaged()
    {
        SetupHeader(AssetReceiptSource.DirectAcquisition, purchaseOrderId: 7);
        SetupPurchaseOrderDetail();
        SetupItems(new Item { Id = 5, IsStockManaged = true });

        var result = await _handler.Handle(DirectAcquisitionCommand(), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ItemIsStockManaged);
    }
}
