using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Assets.Counts.Commands.StartCount;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Counts;

/// <summary>
/// FR-084, FR-085: starting a count freezes the scope description and the
/// system-data snapshot time, and a partial count must name a scope.
/// </summary>
[TestFixture]
public class CountScopeTests
{
    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    private Task<Result<int>> StartAsync(
        AssetCountType countType = AssetCountType.Comprehensive,
        int? locationId = null,
        int? departmentId = null) =>
        new StartCountCommandHandler(_data.Context, _data.Sequence.Object)
            .Handle(new StartCountCommand(
                OperationDate: new DateOnly(2026, 3, 1),
                CountType: countType,
                LocationId: locationId,
                DepartmentId: departmentId,
                Notes: null), CancellationToken.None);

    [Test]
    public async Task Start_WritesTheFrozenScopeAndTheSnapshotTime()
    {
        var result = await StartAsync();

        result.Succeeded.ShouldBeTrue();

        var operation = _data.Table<AssetOperation>().ShouldHaveSingleItem();
        operation.OperationType.ShouldBe(AssetOperationType.Count);
        operation.Status.ShouldBe(AssetOperationStatus.Draft);

        var count = _data.Table<AssetCount>().ShouldHaveSingleItem();
        count.AssetOperationId.ShouldBe(operation.Id);
        count.ResolvedScopeLabel.ShouldNotBeNullOrWhiteSpace();
        count.ResolvedScopeLabel.ShouldContain("كل الأصول");
        count.SnapshotAt.ShouldBeGreaterThan(default(DateTimeOffset));
        count.StartedAt.HasValue.ShouldBeTrue();
        count.CompletedAt.ShouldBeNull();
        count.ReviewedAt.ShouldBeNull();
        count.ReviewedById.ShouldBeNull();
    }

    [Test]
    public async Task Start_WithAPartialCountAndNoScopeDimension_IsRefused()
    {
        var result = await StartAsync(AssetCountType.Partial);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountScopeRequired);
        _data.Table<AssetOperation>().ShouldBeEmpty();
        _data.Table<AssetCount>().ShouldBeEmpty();
    }

    [Test]
    public async Task Start_ResolvesTheFrozenScopeLabelFromTheLocation()
    {
        var location = _data.SeedLocation("LOC-1", "المستودع الرئيسي");

        var result = await StartAsync(AssetCountType.Partial, locationId: location.Id);

        result.Succeeded.ShouldBeTrue();

        var count = _data.Table<AssetCount>().ShouldHaveSingleItem();
        count.LocationId.ShouldBe(location.Id);
        count.ResolvedScopeLabel.ShouldContain("المستودع الرئيسي");
    }

    [Test]
    public async Task Start_WithAnUnknownLocation_IsRefused()
    {
        var result = await StartAsync(AssetCountType.Partial, locationId: 999);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountSourceInvalid);
        _data.Table<AssetCount>().ShouldBeEmpty();
    }

    [Test]
    public async Task Start_WithAnUnknownDepartment_IsRefused()
    {
        var result = await StartAsync(AssetCountType.Partial, departmentId: 999);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountSourceInvalid);
        _data.Table<AssetCount>().ShouldBeEmpty();
    }

    [Test]
    public async Task RecordingALine_NeverRewritesTheFrozenScopeOrTheSnapshot()
    {
        var started = await StartAsync();
        started.Succeeded.ShouldBeTrue();

        var operation = _data.Table<AssetOperation>().Single();
        var before = _data.Table<AssetCount>().Single();

        var record = await new RecordCountLineCommandHandler(_data.Context, AssetOperationTestData.User(10))
            .Handle(new RecordCountLineCommand(
                AssetOperationId: operation.Id,
                AssetId: _data.Asset.Id,
                UnregisteredDescription: null,
                ObservedSerialNumber: null,
                PhysicalLocationId: null,
                PhysicalEmployeeId: null,
                PhysicalDepartmentId: null,
                PhysicalCondition: null,
                FoundState: AssetCountFoundState.Found,
                DiscrepancyNotes: null), CancellationToken.None);

        record.Succeeded.ShouldBeTrue();

        var after = _data.Table<AssetCount>().Single();
        after.ResolvedScopeLabel.ShouldBe(before.ResolvedScopeLabel);
        after.SnapshotAt.ShouldBe(before.SnapshotAt);
        after.StartedAt.ShouldBe(before.StartedAt);
        after.LocationId.ShouldBe(before.LocationId);
        after.DepartmentId.ShouldBe(before.DepartmentId);
    }
}
