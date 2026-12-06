using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Counts;

/// <summary>
/// FR-085…FR-089: a count line records the observation beside the system snapshot,
/// never repeats a registered asset, and never invents system data for an unregistered
/// found item.
/// </summary>
[TestFixture]
public class CountLineTests
{
    private AssetOperationTestData _data = null!;
    private int _counterId;

    [SetUp]
    public void SetUp()
    {
        _data = new AssetOperationTestData();
        _counterId = 10;
    }

    [TearDown]
    public void TearDown() => _data.Dispose();

    private Task<Result> RecordAsync(
        int operationId,
        int? assetId,
        AssetCountFoundState foundState = AssetCountFoundState.Found,
        int? physicalLocationId = null,
        int? physicalEmployeeId = null,
        int? physicalDepartmentId = null,
        AssetCondition? physicalCondition = null,
        string? unregisteredDescription = null,
        string? discrepancyNotes = null) =>
        new RecordCountLineCommandHandler(_data.Context, AssetOperationTestData.User(_counterId))
            .Handle(new RecordCountLineCommand(
                AssetOperationId: operationId,
                AssetId: assetId,
                UnregisteredDescription: unregisteredDescription,
                ObservedSerialNumber: null,
                PhysicalLocationId: physicalLocationId,
                PhysicalEmployeeId: physicalEmployeeId,
                PhysicalDepartmentId: physicalDepartmentId,
                PhysicalCondition: physicalCondition,
                FoundState: foundState,
                DiscrepancyNotes: discrepancyNotes), CancellationToken.None);

    [Test]
    public async Task Record_TakesTheSystemSnapshotAndComputesTheComparison()
    {
        var systemLocation = _data.SeedLocation("LOC-SYS", "موقع النظام");
        var physicalLocation = _data.SeedLocation("LOC-PHY", "الموقع الفعلي");
        var department = _data.SeedDepartment("DEP-1", "الإدارة المالية");
        var custodian = _data.SeedEmployee("EMP-1", department.Id);
        var asset = _data.SeedAsset(
            "AST-002",
            locationId: systemLocation.Id,
            employeeId: custodian.Id,
            departmentId: department.Id,
            condition: AssetCondition.Serviceable);
        var (operation, _) = _data.SeedCount();

        var result = await RecordAsync(
            operation.Id,
            asset.Id,
            physicalLocationId: physicalLocation.Id,
            physicalCondition: AssetCondition.NeedsRepair);

        result.Succeeded.ShouldBeTrue();

        var line = _data.Table<AssetCountLine>().ShouldHaveSingleItem();
        line.LineNumber.ShouldBe(1);
        line.AssetId.ShouldBe(asset.Id);
        line.SystemLocationId.ShouldBe(systemLocation.Id);
        line.SystemEmployeeId.ShouldBe(custodian.Id);
        line.SystemDepartmentId.ShouldBe(department.Id);
        line.SystemCondition.ShouldBe(AssetCondition.Serviceable);
        line.PhysicalLocationId.ShouldBe(physicalLocation.Id);
        line.PhysicalCondition.ShouldBe(AssetCondition.NeedsRepair);
        line.FoundState.ShouldBe(AssetCountFoundState.Found);
        line.IsMatch.ShouldBe(false);
        line.CountedById.ShouldBe(_counterId);
        line.CountedAt.HasValue.ShouldBeTrue();

        // FR-089: the line carries its own concurrency token.
        line.RowVersion.ShouldNotBeEmpty();
    }

    [Test]
    public async Task Record_WhenTheObservationMatchesTheSnapshot_MarksTheLineAsMatch()
    {
        var location = _data.SeedLocation("LOC-1", "الموقع");
        var department = _data.SeedDepartment("DEP-1", "الإدارة");
        var custodian = _data.SeedEmployee("EMP-1", department.Id);
        var asset = _data.SeedAsset(
            "AST-003",
            locationId: location.Id,
            employeeId: custodian.Id,
            departmentId: department.Id,
            condition: AssetCondition.Serviceable);
        var (operation, _) = _data.SeedCount();

        var result = await RecordAsync(
            operation.Id,
            asset.Id,
            physicalLocationId: location.Id,
            physicalEmployeeId: custodian.Id,
            physicalDepartmentId: department.Id,
            physicalCondition: AssetCondition.Serviceable);

        result.Succeeded.ShouldBeTrue();
        _data.Table<AssetCountLine>().Single().IsMatch.ShouldBe(true);
    }

    [Test]
    public async Task Record_TheSameRegisteredAssetTwiceInOneCount_IsRefused()
    {
        var asset = _data.SeedAsset("AST-004");
        var (operation, _) = _data.SeedCount();

        var first = await RecordAsync(operation.Id, asset.Id);
        first.Succeeded.ShouldBeTrue();

        var second = await RecordAsync(operation.Id, asset.Id);

        second.Succeeded.ShouldBeFalse();
        second.Code.ShouldBe(ErrorCodes.Assets.CountAssetAlreadyCounted);
        _data.Table<AssetCountLine>().Count.ShouldBe(1);
    }

    [Test]
    public async Task Record_AnUnregisteredFoundItemWithoutADescription_IsRefused()
    {
        var location = _data.SeedLocation("LOC-1", "الموقع");
        var (operation, _) = _data.SeedCount();

        var result = await RecordAsync(
            operation.Id, assetId: null, physicalLocationId: location.Id);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountUnregisteredItemNeedsDescription);
        _data.Table<AssetCountLine>().ShouldBeEmpty();
    }

    [Test]
    public async Task Record_AnUnregisteredFoundItemWithoutAPhysicalLocation_IsRefused()
    {
        var (operation, _) = _data.SeedCount();

        var result = await RecordAsync(
            operation.Id, assetId: null, unregisteredDescription: "جهاز غير مسجل");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountUnregisteredItemNeedsLocation);
        _data.Table<AssetCountLine>().ShouldBeEmpty();
    }

    [Test]
    public async Task Record_AnUnregisteredFoundItem_InventsNoSystemData()
    {
        var physicalLocation = _data.SeedLocation("LOC-PHY", "الموقع الفعلي");
        var (operation, _) = _data.SeedCount();

        var result = await RecordAsync(
            operation.Id,
            assetId: null,
            physicalLocationId: physicalLocation.Id,
            unregisteredDescription: "طابعة غير مسجلة");

        result.Succeeded.ShouldBeTrue();

        var line = _data.Table<AssetCountLine>().ShouldHaveSingleItem();
        line.AssetId.ShouldBeNull();
        line.UnregisteredDescription.ShouldBe("طابعة غير مسجلة");
        line.PhysicalLocationId.ShouldBe(physicalLocation.Id);
        line.SystemLocationId.ShouldBeNull();
        line.SystemEmployeeId.ShouldBeNull();
        line.SystemDepartmentId.ShouldBeNull();
        line.SystemCondition.ShouldBeNull();
        line.FoundState.ShouldBe(AssetCountFoundState.Found);
        line.IsMatch.ShouldBe(false);
    }

    [Test]
    public async Task Record_AnAssetNotFoundInItsSystemLocation_IsCountedAsDiscrepant()
    {
        var asset = _data.SeedAsset("AST-005");
        var (operation, _) = _data.SeedCount();

        var result = await RecordAsync(
            operation.Id, asset.Id, foundState: AssetCountFoundState.NotFound);

        result.Succeeded.ShouldBeTrue();

        var line = _data.Table<AssetCountLine>().ShouldHaveSingleItem();
        line.FoundState.ShouldBe(AssetCountFoundState.NotFound);
        line.IsMatch.ShouldBe(false);
    }

    [Test]
    public async Task Record_ALineNotYetExamined_HasNoMatchResult()
    {
        var asset = _data.SeedAsset("AST-006");
        var (operation, _) = _data.SeedCount();

        var result = await RecordAsync(
            operation.Id, asset.Id, foundState: AssetCountFoundState.NotExamined);

        result.Succeeded.ShouldBeTrue();
        _data.Table<AssetCountLine>().Single().IsMatch.ShouldBeNull();
    }
}
