using ERP_Government.Application.Assets.Transfers.Commands.CreateTransfer;
using ERP_Government.Application.Assets.Transfers.Commands.ExecuteTransfer;
using ERP_Government.Application.Assets.Transfers.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Transfers;

/// <summary>
/// FR-053 and FR-054 (contracts §5): a document that would change no custody
/// dimension never exists, an execution whose frozen *from* values no longer
/// match the card is refused, and an omitted destination is a different request
/// from a cleared one.
/// </summary>
[TestFixture]
public class TransferRulesTests
{
    private AssetOperationTestData _data = null!;
    private CreateTransferCommandHandler _create = null!;
    private ExecuteTransferCommandHandler _execute = null!;
    private CancellationToken _ct;

    private int _locationId;
    private int _employeeId;
    private int _departmentId;
    private int _otherDepartmentId;

    [SetUp]
    public void SetUp()
    {
        _data = new AssetOperationTestData();
        _ct = CancellationToken.None;
        _create = new CreateTransferCommandHandler(_data.Context, _data.Sequence.Object);
        _execute = new ExecuteTransferCommandHandler(
            _data.Context, AssetOperationTestData.User(7));

        var location = new Location { Code = "LOC-1", Name = "المخزن الرئيسي" };
        var employee = new Employee { EmployeeNumber = "EMP-1", Name = "موظف العهدة" };
        var department = new OrganizationalUnit { Code = "OU-1", Name = "الإدارة المالية" };
        var otherDepartment = new OrganizationalUnit { Code = "OU-2", Name = "الإدارة التقنية" };
        _data.Context.Locations.Add(location);
        _data.Context.Employees.Add(employee);
        _data.Context.OrganizationalUnits.AddRange(department, otherDepartment);
        _data.Context.SaveChanges();

        _locationId = location.Id;
        _employeeId = employee.Id;
        _departmentId = department.Id;
        _otherDepartmentId = otherDepartment.Id;
    }

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task A_transfer_that_would_change_no_dimension_is_refused()
    {
        var asset = Card("AST-1", _locationId, _employeeId, _departmentId);

        // Every destination omitted: the line would end exactly where it starts.
        var result = await _create.Handle(
            new CreateTransferCommand([new TransferLineInput(asset.Id)]), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.TransferNoDimensionChanged);
        _data.Table<AssetOperation>().ShouldBeEmpty();
        _data.Table<AssetTransfer>().ShouldBeEmpty();
        _data.Table<AssetTransferLine>().ShouldBeEmpty();
    }

    [Test]
    public async Task A_transfer_that_moves_one_dimension_records_before_and_after()
    {
        var asset = Card("AST-1", _locationId, _employeeId, _departmentId);

        var created = await _create.Handle(
            new CreateTransferCommand(
                [new TransferLineInput(asset.Id,
                    ToDepartment: TransferTarget.Set(_otherDepartmentId))],
                Reason: "نقل بين الإدارات"),
            _ct);

        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");

        var line = _data.Table<AssetTransferLine>().ShouldHaveSingleItem();
        line.FromDepartmentId.ShouldBe(_departmentId);
        line.ToDepartmentId.ShouldBe(_otherDepartmentId);

        // Omitted destinations materialise as the card's own values (FR-054).
        line.FromLocationId.ShouldBe(_locationId);
        line.ToLocationId.ShouldBe(_locationId);
        line.FromEmployeeId.ShouldBe(_employeeId);
        line.ToEmployeeId.ShouldBe(_employeeId);
        line.OccurredAt.ShouldBeNull();
    }

    [Test]
    public async Task An_execution_whose_source_does_not_match_the_card_is_refused()
    {
        var asset = Card("AST-1", _locationId, _employeeId, _departmentId);
        var operationId = await CreateApprovedAsync(asset.Id);

        // The card is moved behind the document's back before it executes.
        var card = _data.Context.Assets.Single(a => a.Id == asset.Id);
        card.DepartmentId = _otherDepartmentId;
        await _data.Context.SaveChangesAsync(_ct);

        var result = await _execute.Handle(new ExecuteTransferCommand(operationId), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.TransferSourceStateMismatch);

        var operation = _data.Context.AssetOperations.Single(o => o.Id == operationId);
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.ExecutedById.ShouldBeNull();
        _data.Table<AssetTransferLine>().Single().OccurredAt.ShouldBeNull();
    }

    [Test]
    public async Task Executing_a_valid_transfer_moves_the_card_and_completes_the_operation()
    {
        var asset = Card("AST-1", _locationId, _employeeId, _departmentId);
        var operationId = await CreateApprovedAsync(
            asset.Id, new TransferLineInput(asset.Id,
                ToDepartment: TransferTarget.Set(_otherDepartmentId)));

        var result = await _execute.Handle(new ExecuteTransferCommand(operationId), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var card = _data.Context.Assets.Single(a => a.Id == asset.Id);
        card.DepartmentId.ShouldBe(_otherDepartmentId);
        card.LocationId.ShouldBe(_locationId);
        card.EmployeeId.ShouldBe(_employeeId);

        var line = _data.Table<AssetTransferLine>().ShouldHaveSingleItem();
        line.OccurredAt.ShouldNotBeNull();

        var operation = _data.Context.AssetOperations.Single(o => o.Id == operationId);
        operation.Status.ShouldBe(AssetOperationStatus.Completed);
        operation.ExecutedById.ShouldBe(7);
        operation.ExecutedAt.ShouldNotBeNull();
    }

    [Test]
    public async Task An_explicitly_empty_destination_clears_the_assignment()
    {
        var asset = Card("AST-1", _locationId, _employeeId, _departmentId);
        var operationId = await CreateApprovedAsync(
            asset.Id, new TransferLineInput(asset.Id, ToLocation: TransferTarget.Clear));

        var draftLine = _data.Table<AssetTransferLine>().Single();
        draftLine.FromLocationId.ShouldBe(_locationId);
        draftLine.ToLocationId.ShouldBeNull();

        var result = await _execute.Handle(new ExecuteTransferCommand(operationId), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");
        _data.Context.Assets.Single(a => a.Id == asset.Id).LocationId.ShouldBeNull();
    }

    [Test]
    public async Task An_omitted_destination_leaves_the_assignment_alone()
    {
        var asset = Card("AST-1", _locationId, _employeeId, _departmentId);
        var operationId = await CreateApprovedAsync(
            asset.Id, new TransferLineInput(asset.Id,
                ToDepartment: TransferTarget.Set(_otherDepartmentId)));

        var result = await _execute.Handle(new ExecuteTransferCommand(operationId), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var card = _data.Context.Assets.Single(a => a.Id == asset.Id);
        card.LocationId.ShouldBe(_locationId);
        card.EmployeeId.ShouldBe(_employeeId);
        card.DepartmentId.ShouldBe(_otherDepartmentId);
    }

    [Test]
    public async Task Executing_a_transfer_that_is_not_approved_is_refused()
    {
        var asset = Card("AST-1", _locationId, _employeeId, _departmentId);
        var operationId = await CreateApprovedAsync(asset.Id);
        await RevertAsync(operationId, AssetOperationStatus.Draft);

        var result = await _execute.Handle(new ExecuteTransferCommand(operationId), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);

        _data.Context.Assets.Single(a => a.Id == asset.Id).DepartmentId.ShouldBe(_departmentId);
        _data.Table<AssetTransferLine>().Single().OccurredAt.ShouldBeNull();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private Asset Card(string code, int? locationId, int? employeeId, int? departmentId)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            Status = AssetAssetStatus.Active,
            IsActive = true,
            AssetGroup = _data.Group,
            LocationId = locationId,
            EmployeeId = employeeId,
            DepartmentId = departmentId
        };

        _data.Context.Assets.Add(asset);
        _data.Context.SaveChanges();
        return asset;
    }

    private async Task<int> CreateApprovedAsync(int assetId, params TransferLineInput[] lines)
    {
        var created = await _create.Handle(
            new CreateTransferCommand(lines.Length == 0
                ? [new TransferLineInput(assetId, ToDepartment: TransferTarget.Set(_otherDepartmentId))]
                : lines),
            _ct);
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");

        var operation = _data.Context.AssetOperations
            .Single(o => o.Id == created.Value!.AssetOperationId);
        operation.Status = AssetOperationStatus.Approved;
        await _data.Context.SaveChangesAsync(_ct);
        return operation.Id;
    }

    /// <summary>Pushes a seeded operation back to any cell of the lifecycle matrix.</summary>
    private async Task RevertAsync(int operationId, AssetOperationStatus status)
    {
        var operation = _data.Context.AssetOperations.Single(o => o.Id == operationId);
        operation.Status = status;
        operation.ExecutedById = null;
        operation.ExecutedAt = null;
        await _data.Context.SaveChangesAsync(_ct);
    }
}
