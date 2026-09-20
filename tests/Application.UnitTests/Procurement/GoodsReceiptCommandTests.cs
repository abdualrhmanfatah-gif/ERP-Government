using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.Parties.Common;
using ERP_Government.Application.Procurement.Commands.GoodsReceiptNotes.ConfirmGRN;
using ERP_Government.Application.Procurement.Commands.GoodsReceiptNotes.CreateGRN;
using ERP_Government.Application.Procurement.Commands.SupplierInvoices.CreateSupplierInvoice;
using ERP_Government.Application.Procurement.Commands.SupplierInvoices.MatchSupplierInvoice;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Procurement.Entities;
using ERP_Government.Domain.Procurement.Enums;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Procurement;

[TestFixture]
public class GoodsReceiptCommandTests
{
    private ApplicationDbContext _dbContext = null!;
    private Mock<IDocumentSequenceService> _seqMock = null!;
    private Mock<IDocumentStatusLogger> _statusLoggerMock = null!;
    private Mock<IUser> _userMock = null!;
    private int _poId;
    private int _poDetailId;
    private int _encumbranceId;

    [SetUp]
    public async Task Setup()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _dbContext = new ApplicationDbContext(options);

        _seqMock = new Mock<IDocumentSequenceService>();
        _seqMock.Setup(s => s.GenerateNextNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("STX-000001");
        _statusLoggerMock = new Mock<IDocumentStatusLogger>();
        _userMock = new Mock<IUser>();
        _userMock.Setup(u => u.Id).Returns(1);

        var po = new PurchaseOrder
        {
            PONumber = "PO-000001",
            PODate = DateTime.UtcNow,
            SupplierPartyId = 1,
            Status = PurchaseOrderStatus.Issued,
            GrandTotal = 9500m,
            Created = DateTimeOffset.UtcNow
        };
        _dbContext.PurchaseOrders.Add(po);
        await _dbContext.SaveChangesAsync();
        _poId = po.Id;

        var poDetail = new PurchaseOrderDetail
        {
            PurchaseOrderId = po.Id,
            PurchaseRequestDetailId = 1,
            ItemId = 1,
            UnitId = 1,
            OrderedQuantity = 10,
            ReceivedQuantity = 0,
            RemainingQuantity = 10,
            UnitPrice = 950m,
            NetUnitPrice = 950m,
            LineTotal = 9500m,
            Status = PurchaseOrderDetailStatus.Pending,
            Created = DateTimeOffset.UtcNow
        };
        _dbContext.PurchaseOrderDetails.Add(poDetail);
        await _dbContext.SaveChangesAsync();
        _poDetailId = poDetail.Id;

        var encumbrance = new Encumbrance
        {
            EncumbranceNumber = "ENC-000001",
            EncumbranceType = EncumbranceType.Commitment,
            PurchaseOrderId = po.Id,
            DocumentType = "PurchaseOrder",
            DocumentId = po.Id,
            EncumbranceDate = DateOnly.FromDateTime(DateTime.UtcNow),
            TotalAmount = 9500m,
            Status = EncumbranceStatus.Draft,
            Created = DateTimeOffset.UtcNow
        };
        _dbContext.Encumbrances.Add(encumbrance);
        await _dbContext.SaveChangesAsync();
        _encumbranceId = encumbrance.Id;

        _dbContext.EncumbranceLines.Add(new EncumbranceLine
        {
            EncumbranceId = encumbrance.Id,
            BudgetItemId = 1,
            Amount = 9500m
        });
        await _dbContext.SaveChangesAsync();
    }

    [TearDown]
    public void TearDown() => _dbContext?.Dispose();

    private CreateGRNCommandHandler CreateHandler() => new(_dbContext, _seqMock.Object, _userMock.Object);

    private ConfirmGRNCommandHandler ConfirmHandler() => new(_dbContext, _statusLoggerMock.Object, _userMock.Object, _seqMock.Object);

    private CreateGRNCommand CreateCommand(
        decimal received,
        decimal? accepted = null,
        decimal? rejected = null,
        int? poDetailId = null,
        DateTime? grnDate = null,
        int? receivedBy = null)
        => new(
            grnDate ?? DateTime.UtcNow,
            _poId,
            1,
            1,
            receivedBy,
            null,
            [new CreateGRNDetailDto(
                poDetailId ?? _poDetailId, 1, 1, 0m, received, accepted, rejected, 0m, null, null, null, null, null)]);

    [Test]
    public async Task CreateGRN_ShouldDeriveLineDataFromPurchaseOrder_AndDefaultReceiver()
    {
        var result = await CreateHandler().Handle(CreateCommand(received: 10m), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        var detail = await _dbContext.GoodsReceiptNoteDetails.FirstAsync(d => d.GRNId == result.Value);
        detail.OrderedQuantity.ShouldBe(10m);
        detail.RemainingQuantity.ShouldBe(10m);
        detail.UnitCost.ShouldBe(950m);
        detail.AcceptedQuantity.ShouldBe(10m);
        detail.RejectedQuantity.ShouldBe(0m);
        detail.TotalCost.ShouldBe(9500m);

        var grn = await _dbContext.GoodsReceiptNotes.FindAsync(result.Value);
        grn!.ReceivedBy.ShouldBe(1);
    }

    [Test]
    public async Task CreateGRN_OverReceipt_ShouldFailWithArabicMessage()
    {
        var result = await CreateHandler().Handle(CreateCommand(received: 11m), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("تتجاوز الكمية المتبقية"));
        (await _dbContext.GoodsReceiptNotes.CountAsync()).ShouldBe(0);
    }

    [Test]
    public async Task CreateGRN_LineFromAnotherPurchaseOrder_ShouldFail()
    {
        var otherPo = new PurchaseOrder
        {
            PONumber = "PO-000002",
            PODate = DateTime.UtcNow,
            SupplierPartyId = 1,
            Status = PurchaseOrderStatus.Issued,
            GrandTotal = 100m,
            Created = DateTimeOffset.UtcNow
        };
        _dbContext.PurchaseOrders.Add(otherPo);
        await _dbContext.SaveChangesAsync();
        var otherDetail = new PurchaseOrderDetail
        {
            PurchaseOrderId = otherPo.Id,
            PurchaseRequestDetailId = 1,
            ItemId = 1,
            UnitId = 1,
            OrderedQuantity = 5,
            RemainingQuantity = 5,
            UnitPrice = 10m,
            Status = PurchaseOrderDetailStatus.Pending,
            Created = DateTimeOffset.UtcNow
        };
        _dbContext.PurchaseOrderDetails.Add(otherDetail);
        await _dbContext.SaveChangesAsync();

        var result = await CreateHandler().Handle(CreateCommand(received: 1m, poDetailId: otherDetail.Id), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
    }

    [Test]
    public async Task CreateGRN_AcceptedPlusRejectedNotEqualReceived_ShouldFail()
    {
        var result = await CreateHandler().Handle(CreateCommand(received: 10m, accepted: 4m, rejected: 4m), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("يجب أن يساوي الكمية المستلمة"));
    }

    [Test]
    public async Task ConfirmGRN_ShouldAdvancePurchaseOrderByAcceptedQuantity()
    {
        var create = await CreateHandler().Handle(CreateCommand(received: 10m, accepted: 7m, rejected: 3m), CancellationToken.None);
        create.Succeeded.ShouldBeTrue();

        var confirm = await ConfirmHandler().Handle(new ConfirmGRNCommand(create.Value), CancellationToken.None);

        confirm.Succeeded.ShouldBeTrue();
        var poDetail = await _dbContext.PurchaseOrderDetails.FindAsync(_poDetailId);
        poDetail!.ReceivedQuantity.ShouldBe(7m);
        poDetail.RemainingQuantity.ShouldBe(3m);
        poDetail.Status.ShouldBe(PurchaseOrderDetailStatus.PartiallyReceived);
        var po = await _dbContext.PurchaseOrders.FindAsync(_poId);
        po!.Status.ShouldBe(PurchaseOrderStatus.PartiallyReceived);
    }

    [Test]
    public async Task ConfirmGRN_OverReceiptAgainstLiveRemaining_ShouldFailWithoutSideEffects()
    {
        var first = await CreateHandler().Handle(CreateCommand(received: 6m), CancellationToken.None);
        var second = await CreateHandler().Handle(CreateCommand(received: 5m), CancellationToken.None);
        first.Succeeded.ShouldBeTrue();
        second.Succeeded.ShouldBeTrue();

        (await ConfirmHandler().Handle(new ConfirmGRNCommand(first.Value), CancellationToken.None)).Succeeded.ShouldBeTrue();

        var confirmSecond = await ConfirmHandler().Handle(new ConfirmGRNCommand(second.Value), CancellationToken.None);

        confirmSecond.Succeeded.ShouldBeFalse();
        confirmSecond.Errors.ShouldContain(e => e.Contains("تتجاوز الكمية المتبقية"));
        var poDetail = await _dbContext.PurchaseOrderDetails.FindAsync(_poDetailId);
        poDetail!.ReceivedQuantity.ShouldBe(6m);
        var secondGrn = await _dbContext.GoodsReceiptNotes.FindAsync(second.Value);
        secondGrn!.Status.ShouldBe(GRNStatus.Draft);
        (await _dbContext.StockTransactions.CountAsync(t => t.ReferenceId == second.Value)).ShouldBe(0);
    }

    [Test]
    public async Task ConfirmGRN_ShouldPostStockTransactionForAcceptedQuantity()
    {
        var create = await CreateHandler().Handle(CreateCommand(received: 10m, accepted: 7m, rejected: 3m), CancellationToken.None);

        (await ConfirmHandler().Handle(new ConfirmGRNCommand(create.Value), CancellationToken.None)).Succeeded.ShouldBeTrue();

        var transactions = await _dbContext.StockTransactions.ToListAsync();
        transactions.Count.ShouldBe(1);
        var transaction = transactions[0];
        transaction.TransactionType.ShouldBe("Receipt");
        transaction.ReferenceType.ShouldBe("GoodsReceiptNote");
        transaction.ReferenceId.ShouldBe(create.Value);
        transaction.Quantity.ShouldBe(7m);
        transaction.UnitCost.ShouldBe(950m);
        transaction.TotalCost.ShouldBe(6650m);
        transaction.ItemId.ShouldBe(1);
        transaction.WarehouseId.ShouldBe(1);
        transaction.LocationId.ShouldBe(1);
    }

    [Test]
    public async Task ConfirmGRN_ShouldLiquidateEncumbranceByAcceptedValue()
    {
        var create = await CreateHandler().Handle(CreateCommand(received: 10m, accepted: 7m, rejected: 3m), CancellationToken.None);

        (await ConfirmHandler().Handle(new ConfirmGRNCommand(create.Value), CancellationToken.None)).Succeeded.ShouldBeTrue();

        var line = await _dbContext.EncumbranceLines.FirstAsync(l => l.EncumbranceId == _encumbranceId);
        line.LiquidatedAmount.ShouldBe(6650m);
    }

    [Test]
    public async Task ConfirmGRN_SecondReceipt_ShouldCompleteLiquidation()
    {
        var first = await CreateHandler().Handle(CreateCommand(received: 7m), CancellationToken.None);
        (await ConfirmHandler().Handle(new ConfirmGRNCommand(first.Value), CancellationToken.None)).Succeeded.ShouldBeTrue();
        var second = await CreateHandler().Handle(CreateCommand(received: 3m), CancellationToken.None);
        (await ConfirmHandler().Handle(new ConfirmGRNCommand(second.Value), CancellationToken.None)).Succeeded.ShouldBeTrue();

        var line = await _dbContext.EncumbranceLines.FirstAsync(l => l.EncumbranceId == _encumbranceId);
        line.LiquidatedAmount.ShouldBe(9500m);
        var po = await _dbContext.PurchaseOrders.FindAsync(_poId);
        po!.Status.ShouldBe(PurchaseOrderStatus.Received);
    }

    private async Task<int> ConfirmReceiptOfSeven()
    {
        var create = await CreateHandler().Handle(CreateCommand(received: 10m, accepted: 7m, rejected: 3m), CancellationToken.None);
        (await ConfirmHandler().Handle(new ConfirmGRNCommand(create.Value), CancellationToken.None)).Succeeded.ShouldBeTrue();
        return create.Value;
    }

    [Test]
    public async Task CreateSupplierInvoice_AboveAcceptedQuantity_ShouldFail()
    {
        await ConfirmReceiptOfSeven();

        var result = await new CreateSupplierInvoiceCommandHandler(_dbContext, _seqMock.Object).Handle(
            new CreateSupplierInvoiceCommand(
                _poId, "SUP-001", DateOnly.FromDateTime(DateTime.UtcNow), null, null,
                7600m, null, null, null, null, 7600m, null, null,
                [new CreateSupplierInvoiceDetailDto(_poDetailId, null, 1, 8m, 950m, null, null, 7600m, null)]),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("تتجاوز"));
    }

    [Test]
    public async Task CreateSupplierInvoice_CumulativeInvoicingBeyondAccepted_ShouldFail()
    {
        await ConfirmReceiptOfSeven();

        var first = await new CreateSupplierInvoiceCommandHandler(_dbContext, _seqMock.Object).Handle(
            new CreateSupplierInvoiceCommand(
                _poId, "SUP-002", DateOnly.FromDateTime(DateTime.UtcNow), null, null,
                4750m, null, null, null, null, 4750m, null, null,
                [new CreateSupplierInvoiceDetailDto(_poDetailId, null, 1, 5m, 950m, null, null, 4750m, null)]),
            CancellationToken.None);
        first.Succeeded.ShouldBeTrue();

        var second = await new CreateSupplierInvoiceCommandHandler(_dbContext, _seqMock.Object).Handle(
            new CreateSupplierInvoiceCommand(
                _poId, "SUP-003", DateOnly.FromDateTime(DateTime.UtcNow), null, null,
                1900m, null, null, null, null, 1900m, null, null,
                [new CreateSupplierInvoiceDetailDto(_poDetailId, null, 1, 2m, 950m, null, null, 1900m, null)]),
            CancellationToken.None);
        second.Succeeded.ShouldBeTrue();

        var third = await new CreateSupplierInvoiceCommandHandler(_dbContext, _seqMock.Object).Handle(
            new CreateSupplierInvoiceCommand(
                _poId, "SUP-004", DateOnly.FromDateTime(DateTime.UtcNow), null, null,
                950m, null, null, null, null, 950m, null, null,
                [new CreateSupplierInvoiceDetailDto(_poDetailId, null, 1, 1m, 950m, null, null, 950m, null)]),
            CancellationToken.None);
        third.Succeeded.ShouldBeFalse();
    }

    [Test]
    public async Task MatchSupplierInvoice_ShouldRevalidateAcceptedQuantity()
    {
        await ConfirmReceiptOfSeven();

        var valid = new SupplierInvoice
        {
            InvoiceNumber = "SINV-000010",
            SupplierInvoiceNumber = "SUP-010",
            InvoiceDate = DateOnly.FromDateTime(DateTime.UtcNow),
            PurchaseOrderId = _poId,
            SupplierPartyId = 1,
            Status = SupplierInvoiceStatus.Submitted,
            Created = DateTimeOffset.UtcNow
        };
        _dbContext.SupplierInvoices.Add(valid);
        await _dbContext.SaveChangesAsync();
        _dbContext.SupplierInvoiceDetails.Add(new SupplierInvoiceDetail
        {
            SupplierInvoiceId = valid.Id,
            PurchaseOrderDetailId = _poDetailId,
            ItemId = 1,
            Quantity = 7m,
            UnitPrice = 950m
        });
        await _dbContext.SaveChangesAsync();

        var matchValid = await new MatchSupplierInvoiceCommandHandler(_dbContext)
            .Handle(new MatchSupplierInvoiceCommand(valid.Id), CancellationToken.None);
        matchValid.Succeeded.ShouldBeTrue();

        var over = new SupplierInvoice
        {
            InvoiceNumber = "SINV-000011",
            SupplierInvoiceNumber = "SUP-011",
            InvoiceDate = DateOnly.FromDateTime(DateTime.UtcNow),
            PurchaseOrderId = _poId,
            SupplierPartyId = 1,
            Status = SupplierInvoiceStatus.Submitted,
            Created = DateTimeOffset.UtcNow
        };
        _dbContext.SupplierInvoices.Add(over);
        await _dbContext.SaveChangesAsync();
        _dbContext.SupplierInvoiceDetails.Add(new SupplierInvoiceDetail
        {
            SupplierInvoiceId = over.Id,
            PurchaseOrderDetailId = _poDetailId,
            ItemId = 1,
            Quantity = 1m,
            UnitPrice = 950m
        });
        await _dbContext.SaveChangesAsync();

        var matchOver = await new MatchSupplierInvoiceCommandHandler(_dbContext)
            .Handle(new MatchSupplierInvoiceCommand(over.Id), CancellationToken.None);

        matchOver.Succeeded.ShouldBeFalse();
        var reloaded = await _dbContext.SupplierInvoices.FindAsync(over.Id);
        reloaded!.Status.ShouldBe(SupplierInvoiceStatus.Submitted);
    }
}
