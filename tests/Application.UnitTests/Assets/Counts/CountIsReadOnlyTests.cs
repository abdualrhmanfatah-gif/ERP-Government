using ERP_Government.Application.Assets.Counts.Commands.CompleteCount;
using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Assets.Counts.Commands.ReviewCount;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Counts;

/// <summary>
/// FR-090: a count fixes the observation. It changes no value and no custody, invents
/// no settlement operation, and asks the ledger for nothing.
/// </summary>
[TestFixture]
public class CountIsReadOnlyTests
{
    private const int CounterId = 10;
    private const int ReviewerId = 20;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task RecordingADiscrepancy_ChangesNoAssetValueAndNoCustody()
    {
        var systemLocation = _data.SeedLocation("LOC-SYS", "موقع النظام");
        var physicalLocation = _data.SeedLocation("LOC-PHY", "الموقع الفعلي");
        var department = _data.SeedDepartment("DEP-1", "الإدارة المالية");
        var custodian = _data.SeedEmployee("EMP-1", department.Id);
        var asset = _data.SeedAsset(
            "AST-010",
            locationId: systemLocation.Id,
            employeeId: custodian.Id,
            departmentId: department.Id,
            condition: AssetCondition.Serviceable);
        var (operation, _) = _data.SeedCount();

        var result = await new RecordCountLineCommandHandler(_data.Context, AssetOperationTestData.User(CounterId))
            .Handle(new RecordCountLineCommand(
                AssetOperationId: operation.Id,
                AssetId: asset.Id,
                UnregisteredDescription: null,
                ObservedSerialNumber: null,
                PhysicalLocationId: physicalLocation.Id,
                PhysicalEmployeeId: null,
                PhysicalDepartmentId: null,
                PhysicalCondition: AssetCondition.NeedsRepair,
                FoundState: AssetCountFoundState.Found,
                DiscrepancyNotes: "ظهر في موقع غير موقع النظام"), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();

        var observed = _data.Table<Asset>().Single(a => a.Id == asset.Id);
        observed.LocationId.ShouldBe(systemLocation.Id);
        observed.EmployeeId.ShouldBe(custodian.Id);
        observed.DepartmentId.ShouldBe(department.Id);
        observed.Condition.ShouldBe(AssetCondition.Serviceable);

        // The count is the only operation that exists: a discrepancy settles through an
        // independent transfer, registration, or disposal that references the count —
        // never inside the count document itself.
        _data.Table<AssetOperation>()
            .ShouldHaveSingleItem()
            .OperationType.ShouldBe(AssetOperationType.Count);

        _data.Table<AssetCountLine>().ShouldHaveSingleItem()
            .DiscrepancyNotes!.ShouldContain("موقع غير موقع النظام");
    }

    [Test]
    public async Task CompletingACount_AsksTheLedgerForNothing()
    {
        var (operation, count) = _data.SeedCount();

        var reviewed = await new ReviewCountCommandHandler(_data.Context, AssetOperationTestData.User(ReviewerId))
            .Handle(new ReviewCountCommand(operation.Id, operation.RowVersion), CancellationToken.None);
        reviewed.Succeeded.ShouldBeTrue();

        var completed = await new CompleteCountCommandHandler(
                _data.Context, _data.Identity.Object, AssetOperationTestData.User(CounterId))
            .Handle(new CompleteCountCommand(operation.Id, operation.RowVersion), CancellationToken.None);

        completed.Succeeded.ShouldBeTrue();
        operation.Status.ShouldBe(AssetOperationStatus.Completed);

        operation.HasLedgerEffect().ShouldBeFalse();
        operation.DomainEvents.ShouldBeEmpty();
        _data.Table<AssetOperationJournalEntry>().ShouldBeEmpty();
        _data.Table<OutboxMessage>().ShouldBeEmpty();
        count.CompletedAt.HasValue.ShouldBeTrue();
    }
}
