using ERP_Government.Application.Assets.Receipts.Commands.ExecuteReceipt;
using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.UnitTests.Assets;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Procurement.Entities;
using ERP_Government.Domain.Procurement.Enums;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Receipts;

/// <summary>
/// FR-030…FR-033: the refusal gates of receipt execution — an un-inspected line,
/// an already-bound line, an already-completed execution, and every stale source
/// is refused before any claim is made. The set-based claim and completion
/// behavior (the cap, the cumulative per-source reservation, and the created
/// cards) is proven against SQL Server in
/// <c>Infrastructure.IntegrationTests/Assets/ExecuteReceiptCapTests</c>, because
/// the in-memory provider cannot execute <c>ExecuteUpdate</c>.
/// </summary>
[TestFixture]
public class ExecuteReceiptCommandTests
{
    private AssetOperationTestData _scaffold = null!;
    private ExecuteReceiptCommandHandler _handler = null!;
    private AssetOperation _operation = null!;

    [SetUp]
    public void SetUp()
    {
        _scaffold = new AssetOperationTestData();
        _handler = new ExecuteReceiptCommandHandler(_scaffold.Context, _scaffold.Sequence.Object);
        _operation = _scaffold.Operation(
            AssetOperationType.Receipt,
            AssetOperationStatus.Approved,
            approvedById: 9);
    }

    [TearDown]
    public void TearDown() => _scaffold.Dispose();

    private ApplicationDbContext Context => _scaffold.Context;

    private void SetupStockSource(int quantity, decimal conversionFactor = 1m)
    {
        _scaffold.Seed(new StockTransaction
        {
            Id = 10,
            ItemId = 7,
            UnitId = 1,
            Quantity = quantity,
            ConversionFactor = conversionFactor,
            ReferenceType = ReceiptSourceTypes.AssetDirectedReferenceType
        });

        _scaffold.Seed(new AssetReceipt
        {
            AssetOperationId = _operation.Id,
            SourceType = AssetReceiptSource.InventoryIssue,
            LocationId = 3,
            ReceivedByEmployeeId = 4
        });
    }

    private void SetupPurchaseOrderSource(bool stockReceived = false)
    {
        _scaffold.Seed(new PurchaseOrderDetail
        {
            Id = 20,
            PurchaseOrderId = 77,
            ItemId = 7,
            UnitId = 1,
            OrderedQuantity = 5,
            ReceivedQuantity = 0,
            RemainingQuantity = 5
        });

        _scaffold.Seed(new Item { Id = 7, Name = "عنصر مباشر", IsStockManaged = false });

        _scaffold.Seed(new AssetReceipt
        {
            AssetOperationId = _operation.Id,
            SourceType = AssetReceiptSource.DirectAcquisition,
            SourcePurchaseOrderId = 77,
            LocationId = 3,
            ReceivedByEmployeeId = 4
        });

        if (stockReceived)
        {
            _scaffold.Seed(new GoodsReceiptNote { Id = 1, PurchaseOrderId = 77, Status = GRNStatus.Confirmed });
            _scaffold.Seed(new GoodsReceiptNoteDetail
            {
                GRNId = 1,
                PurchaseOrderDetailId = 20,
                ItemId = 7,
                UnitId = 1,
                OrderedQuantity = 5,
                ReceivedQuantity = 5,
                RemainingQuantity = 0
            });
        }
    }

    private void SetupLines(params AssetReceiptLine[] lines)
    {
        foreach (var line in lines)
            line.AssetOperationId = _operation.Id;

        _scaffold.Seed(lines);
    }

    private static AssetReceiptLine Accepted(int lineNumber, bool direct = false, int assetId = 0) => new()
    {
        Id = lineNumber,
        LineNumber = lineNumber,
        SourceStockTransactionId = direct ? null : 10,
        SourcePurchaseOrderDetailId = direct ? 20 : null,
        Description = "وحدة مستلمة",
        InspectionStatus = AssetInspectionStatus.Accepted,
        AssetId = assetId == 0 ? null : assetId
    };

    private Task<Result> Handle() =>
        _handler.Handle(new ExecuteReceiptCommand(_operation.Id, 9), CancellationToken.None);

    private decimal StockClaim =>
        Context.StockTransactions.AsNoTracking().Single(s => s.Id == 10).AssetUnitsConsumedBase;

    [Test]
    public async Task Handle_LineNotInspected_ReturnsReceiptLineNotInspected()
    {
        SetupStockSource(10);
        SetupLines(new AssetReceiptLine
        {
            Id = 1,
            LineNumber = 1,
            SourceStockTransactionId = 10,
            InspectionStatus = AssetInspectionStatus.PendingInspection
        });

        var result = await Handle();

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptLineNotInspected);
        StockClaim.ShouldBe(0);
    }

    [Test]
    public async Task Handle_LineAlreadyBoundToACard_ReturnsReceiptLineAlreadyAccepted()
    {
        SetupStockSource(quantity: 5);
        SetupLines(Accepted(1, assetId: 42));

        var result = await Handle();

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptLineAlreadyAccepted);
        StockClaim.ShouldBe(0);
    }

    [Test]
    public async Task Handle_OperationAlreadyCompleted_ReturnsReceiptLineAlreadyAccepted()
    {
        _operation.Status = AssetOperationStatus.Completed;
        Context.SaveChanges();

        SetupStockSource(quantity: 5);
        SetupLines(Accepted(1));

        var result = await Handle();

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptLineAlreadyAccepted);
        StockClaim.ShouldBe(0);
    }

    [Test]
    public async Task Handle_PurchaseOrderAlreadyReceivedOnStockSide_IsRefused()
    {
        // FR-033 at detail level: mixed order — the stock side took detail 20 so
        // the asset side refuses that detail while the order itself may proceed.
        SetupPurchaseOrderSource(stockReceived: true);
        SetupLines(Accepted(1, direct: true));

        var result = await Handle();

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptSourceInvalid);
        Context.PurchaseOrderDetails.AsNoTracking()
            .Single(d => d.Id == 20).AssetUnitsConsumedBase.ShouldBe(0);
    }

    [Test]
    public async Task Handle_PurchaseOrderDetailNotOnTheReceiptOrder_IsRefused()
    {
        SetupPurchaseOrderSource();
        SetupLines(Accepted(1, direct: true));

        // Point the receipt at a different order than the one the detail belongs to.
        var receipt = Context.AssetReceipts.Single(r => r.AssetOperationId == _operation.Id);
        receipt.SourcePurchaseOrderId = 88;
        Context.SaveChanges();

        var result = await Handle();

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptSourceInvalid);
        Context.PurchaseOrderDetails.AsNoTracking()
            .Single(d => d.Id == 20).AssetUnitsConsumedBase.ShouldBe(0);
    }
}
