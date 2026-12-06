using ERP_Government.Application.Assets.Receipts.Commands.CreateReceipt;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Procurement.Entities;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Receipts;

/// <summary>
/// FR-023, FR-024: a receipt is a draft <see cref="AssetOperation"/> plus its
/// header, and location and receiving employee are mandatory.
/// </summary>
[TestFixture]
public class CreateReceiptCommandTests
{
    private CreateReceiptCommandHandler _handler = null!;
    private Mock<IApplicationDbContext> _contextMock = null!;
    private Mock<IDocumentSequenceService> _sequenceServiceMock = null!;

    [SetUp]
    public void SetUp()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _sequenceServiceMock = new Mock<IDocumentSequenceService>();
        _handler = new CreateReceiptCommandHandler(_contextMock.Object, _sequenceServiceMock.Object);
    }

    private void SetupDependencies(
        Location[]? locations = null,
        Employee[]? employees = null,
        PurchaseOrder[]? orders = null)
    {
        var locationSeed = locations ?? [new Location { Id = 1 }];
        var employeeSeed = employees ?? [new Employee { Id = 1 }];
        var orderSeed = orders ?? [];

        _contextMock.Setup(c => c.Locations)
            .Returns(locationSeed.AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(c => c.Employees)
            .Returns(employeeSeed.AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(c => c.PurchaseOrders)
            .Returns(orderSeed.AsQueryable().BuildMockForAsync().Object);
    }

    private void SetupOperations(params AssetOperation[] operations)
    {
        var mock = operations.AsQueryable().BuildMockForAsync();
        mock.Setup(m => m.Add(It.IsAny<AssetOperation>()))
            .Callback<AssetOperation>(o => o.Id = operations.Length > 0 ? operations.Max(x => x.Id) + 1 : 1);
        _contextMock.Setup(c => c.AssetOperations).Returns(mock.Object);
    }

    private void SetupReceipts(params AssetReceipt[] receipts)
    {
        var mock = receipts.AsQueryable().BuildMockForAsync();
        mock.Setup(m => m.Add(It.IsAny<AssetReceipt>()))
            .Callback<AssetReceipt>(r => r.AssetOperationId = receipts.Length > 0 ? receipts.Max(x => x.AssetOperationId) + 1 : 1);
        _contextMock.Setup(c => c.AssetReceipts).Returns(mock.Object);
    }

    private void SetupSave() =>
        _contextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

    private static CreateReceiptCommand ValidCommand(
        AssetReceiptSource sourceType = AssetReceiptSource.InventoryIssue,
        int locationId = 1,
        int employeeId = 1,
        int? purchaseOrderId = null) =>
        new(
            OperationDate: new DateOnly(2026, 3, 1),
            SourceType: sourceType,
            LocationId: locationId,
            ReceivedByEmployeeId: employeeId,
            SourcePurchaseOrderId: purchaseOrderId,
            SourcePartyId: null,
            HandoverReference: null,
            Notes: null);

    [Test]
    public async Task Handle_ValidCommand_CreatesDraftReceiptOperation()
    {
        _sequenceServiceMock.Setup(s => s.GenerateNextNumberAsync("AssetOperation", It.IsAny<CancellationToken>()))
            .ReturnsAsync("ASOP-000001");
        SetupDependencies();
        SetupOperations();
        SetupReceipts();
        SetupSave();

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        result.Value.ShouldBeGreaterThan(0);
        _contextMock.Verify(c => c.AssetOperations.Add(It.Is<AssetOperation>(o =>
            o.OperationType == AssetOperationType.Receipt
            && o.Status == AssetOperationStatus.Draft
            && o.OperationNumber == "ASOP-000001")), Times.Once);
    }

    [Test]
    public async Task Handle_MissingLocation_ReturnsReceiptLocationRequired()
    {
        _sequenceServiceMock.Setup(s => s.GenerateNextNumberAsync("AssetOperation", It.IsAny<CancellationToken>()))
            .ReturnsAsync("ASOP-000001");
        SetupDependencies(locations: []);
        SetupOperations();
        SetupReceipts();
        SetupSave();

        var result = await _handler.Handle(ValidCommand(locationId: 0), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptLocationRequired);
    }

    [Test]
    public async Task Handle_MissingReceivingEmployee_ReturnsReceiptEmployeeRequired()
    {
        _sequenceServiceMock.Setup(s => s.GenerateNextNumberAsync("AssetOperation", It.IsAny<CancellationToken>()))
            .ReturnsAsync("ASOP-000001");
        SetupDependencies(employees: []);
        SetupOperations();
        SetupReceipts();
        SetupSave();

        var result = await _handler.Handle(ValidCommand(employeeId: 0), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptEmployeeRequired);
    }

    [Test]
    public async Task Handle_DirectAcquisitionWithoutPurchaseOrder_ReturnsReceiptPurchaseOrderRequired()
    {
        _sequenceServiceMock.Setup(s => s.GenerateNextNumberAsync("AssetOperation", It.IsAny<CancellationToken>()))
            .ReturnsAsync("ASOP-000001");
        SetupDependencies();
        SetupOperations();
        SetupReceipts();
        SetupSave();

        var result = await _handler.Handle(
            ValidCommand(sourceType: AssetReceiptSource.DirectAcquisition), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptPurchaseOrderRequired);
    }

    [Test]
    public async Task Handle_DirectAcquisitionWithUnknownPurchaseOrder_ReturnsReceiptSourceInvalid()
    {
        _sequenceServiceMock.Setup(s => s.GenerateNextNumberAsync("AssetOperation", It.IsAny<CancellationToken>()))
            .ReturnsAsync("ASOP-000001");
        SetupDependencies();
        SetupOperations();
        SetupReceipts();
        SetupSave();

        var result = await _handler.Handle(
            ValidCommand(sourceType: AssetReceiptSource.DirectAcquisition, purchaseOrderId: 999), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReceiptSourceInvalid);
    }
}
