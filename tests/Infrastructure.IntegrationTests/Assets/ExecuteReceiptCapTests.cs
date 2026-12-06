using ERP_Government.Application.Assets.Receipts.Commands.ExecuteReceipt;
using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Parties.Entities;
using ERP_Government.Domain.Parties.Enums;
using ERP_Government.Domain.Procurement.Entities;
using ERP_Government.Domain.Procurement.Enums;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace ERP_Government.Infrastructure.IntegrationTests.Assets;

/// <summary>
/// FR-030…FR-033, R08 — receipt execution against real SQL Server: the accepted
/// lines are claimed atomically against each source's remaining quantity (R08),
/// every accepted line becomes exactly one card carrying its own item, a rejected
/// unit produces nothing, a failed claim rolls the whole execution back, and two
/// concurrent executions of one receipt cannot both complete. The in-memory
/// provider cannot execute the set-based claims, so nothing else proves these.
/// </summary>
[TestFixture]
public sealed class ExecuteReceiptCapTests : IntegrationTestBase
{
    /// <summary>The card-code stub: AST-000050, AST-000051, ….</summary>
    private sealed class StubSequence : IDocumentSequenceService
    {
        private int _next = 50;

        public Task<string> GenerateNextNumberAsync(string documentType, CancellationToken cancellationToken = default) =>
            Task.FromResult($"AST-{_next++:D6}");
    }

    private ApplicationDbContext _context = null!;
    private ExecuteReceiptCommandHandler _handler = null!;
    private AssetOperation _operation = null!;
    private Location _location = null!;
    private Employee _employee = null!;
    private int _groupId;
    private Item _itemStock = null!;
    private Item _itemDirect = null!;
    private Unit _unit = null!;
    private Warehouse _warehouse = null!;
    private int _receiptPurchaseOrderId;

    [SetUp]
    public async Task SeedBaseAsync()
    {
        _context = TestDatabase.CreateContext();
        _handler = new ExecuteReceiptCommandHandler(_context, new StubSequence());

        _location = new Location { Code = "LOC-REC-1", Name = "موقع الاستلام" };
        _employee = new Employee { Name = "المستلم", IsActive = true };
        _unit = new Unit { Code = "UNIT-REC-1", Name = "قطعة" };
        _warehouse = new Warehouse { Code = "WHS-REC-1", Name = "مخزن الاستلام" };
        var organizationalUnit = new OrganizationalUnit { Code = "OU-REC-1", Name = "وحدة الاستلام" };
        var approver = new User { Login = "exec-receipt-approver", RoleId = 0, IsActive = true };
        var approverRole = new SecurityRole { Code = "ROLE-REC-EXEC", Name = "منفّذ الاستلام", IsActive = true };
        var group = new AssetGroup
        {
            Code = "GRP-REC-1",
            Name = "مجموعة الاستلام",
            AssetCategory = "أجهزة"
        };
        _context.Units.Add(_unit);
        await _context.SaveChangesAsync();
        _itemStock = new Item
        {
            Code = "ITM-STOCK-1",
            Name = "حاسب مخزني",
            UnitId = _unit.Id,
            ItemType = "Physical",
            IsStockManaged = true
        };
        _itemDirect = new Item
        {
            Code = "ITM-DIRECT-1",
            Name = "مبنى غير مخزني",
            UnitId = _unit.Id,
            ItemType = "Physical",
            IsStockManaged = false
        };
        _context.AddRange(_location, organizationalUnit, group, _itemStock, _itemDirect);
        await _context.SaveChangesAsync();
        _warehouse.LocationId = _location.Id;
        _context.Warehouses.Add(_warehouse);
        await _context.SaveChangesAsync();
        _employee.OrganizationalUnitId = organizationalUnit.Id;
        _context.Employees.Add(_employee);
        _context.SecurityRoles.Add(approverRole);
        await _context.SaveChangesAsync();
        approver.RoleId = approverRole.Id;
        _context.Users.Add(approver);
        await _context.SaveChangesAsync();
        _groupId = group.Id;

        _operation = new AssetOperation
        {
            OperationNumber = "ASOP-R000001",
            OperationType = AssetOperationType.Receipt,
            OperationDate = TestDataSeeder.DocumentDate,
            Status = AssetOperationStatus.Approved,
            ApprovedById = approver.Id
        };
        _context.AssetOperations.Add(_operation);
        await _context.SaveChangesAsync();
    }

    [TearDown]
    public async Task DisposeContextAsync() => await _context.DisposeAsync();

    private async Task SeedReceiptAsync(
        AssetReceiptSource sourceType = AssetReceiptSource.InventoryIssue,
        int? purchaseOrderId = null)
    {
        _context.AssetReceipts.Add(new AssetReceipt
        {
            AssetOperationId = _operation.Id,
            SourceType = sourceType,
            SourcePurchaseOrderId = purchaseOrderId,
            LocationId = _location.Id,
            ReceivedByEmployeeId = _employee.Id
        });
        await _context.SaveChangesAsync();
    }

    /// <summary>Seeds a stock-issued source and returns its real (identity) id.</summary>
    private async Task<int> SeedStockSourceAsync(decimal quantity, decimal conversionFactor = 1m)
    {
        var stockTransaction = new StockTransaction
        {
            ItemId = _itemStock.Id,
            UnitId = _unit.Id,
            WarehouseId = _warehouse.Id,
            LocationId = _location.Id,
            Quantity = quantity,
            ConversionFactor = conversionFactor,
            ReferenceType = ReceiptSourceTypes.AssetDirectedReferenceType
        };
        _context.StockTransactions.Add(stockTransaction);
        await _context.SaveChangesAsync();

        return stockTransaction.Id;
    }

    /// <summary>Seeds a direct path's purchase-order detail and returns its real id.</summary>
    private async Task<int> SeedPurchaseOrderDetailAsync(decimal remainingQuantity)
    {
        var supplier = new Party
        {
            PartyCode = "PTY-REC-1",
            PartyType = PartyType.Supplier,
            NameAr = "المورد التجريبي"
        };
        var purchaseOrder = new PurchaseOrder
        {
            PONumber = "PO-REC-1",
            PODate = DateTime.UtcNow,
            SupplierPartyId = supplier.Id,
            CurrencyCode = "TST",
            Status = PurchaseOrderStatus.Approved
        };
        _context.Parties.Add(supplier);
        await _context.SaveChangesAsync();
        purchaseOrder.SupplierPartyId = supplier.Id;
        _context.PurchaseOrders.Add(purchaseOrder);
        await _context.SaveChangesAsync();

        var detail = new PurchaseOrderDetail
        {
            PurchaseOrderId = purchaseOrder.Id,
            ItemId = _itemDirect.Id,
            UnitId = _unit.Id,
            OrderedQuantity = remainingQuantity,
            ReceivedQuantity = 0,
            RemainingQuantity = remainingQuantity
        };
        _context.PurchaseOrderDetails.Add(detail);
        await _context.SaveChangesAsync();

        _receiptPurchaseOrderId = purchaseOrder.Id;
        return detail.Id;
    }

    private AssetReceiptLine AcceptedLine(
        int lineNumber,
        int? stockSourceId = null,
        int? purchaseOrderDetailId = null,
        AssetInspectionStatus status = AssetInspectionStatus.Accepted) =>
        new()
        {
            AssetOperationId = _operation.Id,
            LineNumber = lineNumber,
            SourceStockTransactionId = stockSourceId,
            SourcePurchaseOrderDetailId = purchaseOrderDetailId,
            Description = "وحدة مستلمة",
            InspectionStatus = status
        };

    private List<Asset> Cards() =>
        _context.Assets.Where(a => a.AssetGroupId == _groupId).ToList();

    [Test]
    public async Task EveryAcceptedLine_BecomesOneCardBoundToTheLine()
    {
        var stockSourceId = await SeedStockSourceAsync(quantity: 2);
        await SeedReceiptAsync();

        _context.AssetReceiptLines.AddRange(
            AcceptedLine(1, stockSourceId),
            AcceptedLine(2, stockSourceId));
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new ExecuteReceiptCommand(_operation.Id, _groupId), CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);

        var cards = Cards();
        cards.Count.ShouldBe(2);
        cards.All(c => c.Status == AssetAssetStatus.Draft).ShouldBeTrue();
        cards.All(c => c.Code.StartsWith("AST-")).ShouldBeTrue();
        cards.All(c => c.ItemId == _itemStock.Id).ShouldBeTrue();

        var lines = await _context.AssetReceiptLines
            .Where(l => l.AssetOperationId == _operation.Id)
            .OrderBy(l => l.LineNumber)
            .ToListAsync();
        lines[0].AssetId.ShouldNotBeNull();
        lines[1].AssetId.ShouldNotBeNull();
        lines[0].AssetId.ShouldNotBe(lines[1].AssetId);
        lines.Select(l => l.AssetId).ShouldBe(cards.Select(c => (int?)c.Id).ToList());

        (await _context.AssetOperations.AsNoTracking().SingleAsync(o => o.Id == _operation.Id))
            .Status.ShouldBe(AssetOperationStatus.Completed);
        (await _context.AssetReceipts.AsNoTracking().SingleAsync(r => r.AssetOperationId == _operation.Id))
            .ReceivedAt.ShouldNotBeNull();

        (await _context.StockTransactions.AsNoTracking().SingleAsync(s => s.Id == stockSourceId))
            .AssetUnitsConsumedBase.ShouldBe(2m);
    }

    [Test]
    public async Task OvershootingClaim_IsRefusedAndRollsBackEverything()
    {
        var stockSourceId = await SeedStockSourceAsync(quantity: 2);
        await SeedReceiptAsync();

        _context.AssetReceiptLines.AddRange(
            AcceptedLine(1, stockSourceId),
            AcceptedLine(2, stockSourceId),
            AcceptedLine(3, stockSourceId));
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new ExecuteReceiptCommand(_operation.Id, _groupId), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptQuantityExceeded);

        (await _context.StockTransactions.AsNoTracking().SingleAsync(s => s.Id == stockSourceId))
            .AssetUnitsConsumedBase.ShouldBe(0m);
        Cards().Count.ShouldBe(0);
        (await _context.AssetOperations.AsNoTracking().SingleAsync(o => o.Id == _operation.Id))
            .Status.ShouldBe(AssetOperationStatus.Approved);
        (await _context.AssetReceiptLines.AsNoTracking().CountAsync(l => l.AssetId != null)).ShouldBe(0);
    }

    [Test]
    public async Task UoM_IsNormalisedBeforeComparing()
    {
        // 5 boxes of 12 => 60 issuable base units (FR-030, data-model §4.2).
        var stockSourceId = await SeedStockSourceAsync(quantity: 5, conversionFactor: 12m);
        await SeedReceiptAsync();

        for (var line = 1; line <= 60; line++)
            _context.AssetReceiptLines.Add(AcceptedLine(line, stockSourceId));
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new ExecuteReceiptCommand(_operation.Id, _groupId), CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);
        (await _context.StockTransactions.AsNoTracking().SingleAsync(s => s.Id == stockSourceId))
            .AssetUnitsConsumedBase.ShouldBe(60m);
        Cards().Count.ShouldBe(60);
    }

    [Test]
    public async Task ClaimIsCumulativeAcrossOperations_SecondExecutionIsRefused()
    {
        // FR-030/R08: a previous receipt consumed the source; a later receipt with
        // two more lines cannot over-issue what remains — the reservation persists
        // per source across every execution that shares it, past or current.
        var stockSourceId = await SeedStockSourceAsync(quantity: 2);
        await SeedReceiptAsync();

        _context.AssetReceiptLines.AddRange(AcceptedLine(1, stockSourceId), AcceptedLine(2, stockSourceId));
        await _context.SaveChangesAsync();

        var first = await _handler.Handle(new ExecuteReceiptCommand(_operation.Id, _groupId), CancellationToken.None);
        first.Succeeded.ShouldBeTrue(first.Message);

        var secondOperation = new AssetOperation
        {
            OperationNumber = "ASOP-R000002",
            OperationType = AssetOperationType.Receipt,
            OperationDate = TestDataSeeder.DocumentDate,
            Status = AssetOperationStatus.Approved,
            ApprovedById = _operation.ApprovedById
        };
        _context.AssetOperations.Add(secondOperation);
        await _context.SaveChangesAsync();

        _context.AssetReceipts.Add(new AssetReceipt
        {
            AssetOperationId = secondOperation.Id,
            SourceType = AssetReceiptSource.InventoryIssue,
            LocationId = _location.Id,
            ReceivedByEmployeeId = _employee.Id
        });
        await _context.SaveChangesAsync();

        _context.AssetReceiptLines.AddRange(
            new AssetReceiptLine
            {
                AssetOperationId = secondOperation.Id,
                LineNumber = 1,
                SourceStockTransactionId = stockSourceId,
                SourcePurchaseOrderDetailId = null,
                Description = "وحدة مستلمة",
                InspectionStatus = AssetInspectionStatus.Accepted
            },
            new AssetReceiptLine
            {
                AssetOperationId = secondOperation.Id,
                LineNumber = 2,
                SourceStockTransactionId = stockSourceId,
                SourcePurchaseOrderDetailId = null,
                Description = "وحدة مستلمة",
                InspectionStatus = AssetInspectionStatus.Accepted
            });
        await _context.SaveChangesAsync();

        var second = await new ExecuteReceiptCommandHandler(TestDatabase.CreateContext(), new StubSequence())
            .Handle(new ExecuteReceiptCommand(secondOperation.Id, _groupId), CancellationToken.None);

        second.Succeeded.ShouldBeFalse();
        second.Code.ShouldBe(ErrorCodes.Assets.ReceiptQuantityExceeded);

        (await _context.StockTransactions.AsNoTracking().SingleAsync(s => s.Id == stockSourceId))
            .AssetUnitsConsumedBase.ShouldBe(2m);
        (await _context.AssetOperations.AsNoTracking().SingleAsync(o => o.Id == secondOperation.Id))
            .Status.ShouldBe(AssetOperationStatus.Approved);
    }

    [Test]
    public async Task DirectAcquisition_CreatesCardsCarryingTheDirectPathItem()
    {
        // FR-026/FR-035b: the direct path's lines bind to purchase-order details
        // and the card must carry the item of the detail (not a guessed one).
        var detailId = await SeedPurchaseOrderDetailAsync(remainingQuantity: 5);
        await SeedReceiptAsync(AssetReceiptSource.DirectAcquisition, purchaseOrderId: _receiptPurchaseOrderId);

        _context.AssetReceiptLines.AddRange(
            AcceptedLine(1, purchaseOrderDetailId: detailId),
            AcceptedLine(2, purchaseOrderDetailId: detailId));
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new ExecuteReceiptCommand(_operation.Id, _groupId), CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);
        (await _context.PurchaseOrderDetails.AsNoTracking().SingleAsync(d => d.Id == detailId))
            .AssetUnitsConsumedBase.ShouldBe(2m);
        Cards().All(c => c.ItemId == _itemDirect.Id).ShouldBeTrue();
        Cards().Count.ShouldBe(2);
    }

    [Test]
    public async Task RejectedLine_ProducesNoCardAndNoClaim()
    {
        var stockSourceId = await SeedStockSourceAsync(quantity: 5);
        await SeedReceiptAsync();

        _context.AssetReceiptLines.AddRange(
            AcceptedLine(1, stockSourceId, status: AssetInspectionStatus.Rejected),
            AcceptedLine(2, stockSourceId));
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new ExecuteReceiptCommand(_operation.Id, _groupId), CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);

        Cards().Count.ShouldBe(1);
        (await _context.StockTransactions.AsNoTracking().SingleAsync(s => s.Id == stockSourceId))
            .AssetUnitsConsumedBase.ShouldBe(1m);

        var rejectedLine = await _context.AssetReceiptLines
            .SingleAsync(l => l.AssetOperationId == _operation.Id && l.InspectionStatus == AssetInspectionStatus.Rejected);
        rejectedLine.AssetId.ShouldBeNull();
    }

    [Test]
    public async Task ConcurrentExecutionsOfTheSameReceipt_OnlyOneCompletes()
    {
        // FR-013c/R08: two executions of one receipt — exactly one completes; the
        // loser's completion compare-and-set finds zero rows and its transaction
        // rolls back, leaving the winner's cards and claim as the whole truth.
        var stockSourceId = await SeedStockSourceAsync(quantity: 1);
        await SeedReceiptAsync();

        _context.AssetReceiptLines.Add(AcceptedLine(1, stockSourceId));
        await _context.SaveChangesAsync();

        var executions = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var context = TestDatabase.CreateContext();
            return await new ExecuteReceiptCommandHandler(context, new StubSequence())
                .Handle(new ExecuteReceiptCommand(_operation.Id, _groupId), CancellationToken.None);
        });
        var results = await Task.WhenAll(executions);

        results.Count(r => r.Succeeded).ShouldBe(1);
        Cards().Count.ShouldBe(1);
        (await _context.StockTransactions.AsNoTracking().SingleAsync(s => s.Id == stockSourceId))
            .AssetUnitsConsumedBase.ShouldBe(1m);
        (await _context.AssetOperations.AsNoTracking().SingleAsync(o => o.Id == _operation.Id))
            .Status.ShouldBe(AssetOperationStatus.Completed);
    }
}
