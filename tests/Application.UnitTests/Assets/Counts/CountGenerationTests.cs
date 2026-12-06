using ERP_Government.Application.Assets.Counts.Commands.StartCount;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Counts;

/// <summary>
/// FR-084…FR-086: starting a count generates one unexamined line per active asset in the
/// frozen scope, numbered in a stable asset-id order, with the system snapshot copied onto
/// every line so a later observation can be compared without re-reading the asset.
/// </summary>
[TestFixture]
public class CountGenerationTests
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
                DepartmentId: departmentId), CancellationToken.None);

    [Test]
    public async Task Start_generates_one_unexamined_line_per_active_asset_in_the_scope()
    {
        var location = _data.SeedLocation("LOC-GEN", "المستودع الرئيسي");
        var department = _data.SeedDepartment("DEP-GEN", "الإدارة المالية");
        var custodian = _data.SeedEmployee("EMP-GEN", department.Id);

        var first = _data.SeedAsset(
            "AST-GEN-1",
            locationId: location.Id,
            employeeId: custodian.Id,
            departmentId: department.Id,
            condition: AssetCondition.Serviceable);

        var second = _data.SeedAsset(
            "AST-GEN-2",
            locationId: location.Id,
            condition: AssetCondition.NeedsRepair);

        var inactive = _data.SeedAsset("AST-GEN-3", locationId: location.Id);
        inactive.IsActive = false;
        _data.Context.SaveChanges();

        var result = await StartAsync(AssetCountType.Partial, locationId: location.Id);

        result.Succeeded.ShouldBeTrue();

        var lines = _data.Table<AssetCountLine>().OrderBy(l => l.LineNumber).ToList();
        lines.Select(l => l.AssetId).ShouldBe([first.Id, second.Id]);
        lines.Select(l => l.LineNumber).ShouldBe([1, 2]);
        lines.ShouldAllBe(l => l.FoundState == AssetCountFoundState.NotExamined);
        lines.ShouldAllBe(l => l.IsMatch == null);
        lines.ShouldAllBe(l => l.AssetOperationId == result.Value);

        var firstLine = lines[0];
        firstLine.SystemLocationId.ShouldBe(location.Id);
        firstLine.SystemEmployeeId.ShouldBe(custodian.Id);
        firstLine.SystemDepartmentId.ShouldBe(department.Id);
        firstLine.SystemCondition.ShouldBe(AssetCondition.Serviceable);

        lines[1].SystemCondition.ShouldBe(AssetCondition.NeedsRepair);
    }

    [Test]
    public async Task Start_numbers_the_lines_in_asset_id_order_not_code_order()
    {
        var location = _data.SeedLocation("LOC-ORD", "قاعة الترتيب");
        var higherCode = _data.SeedAsset("AST-ZZZ", locationId: location.Id);
        var lowerCode = _data.SeedAsset("AST-AAA", locationId: location.Id);

        await StartAsync(AssetCountType.Partial, locationId: location.Id);

        var lines = _data.Table<AssetCountLine>().OrderBy(l => l.LineNumber).ToList();
        lines.Select(l => l.AssetId).ShouldBe([higherCode.Id, lowerCode.Id]);
    }

    [Test]
    public async Task Start_filters_the_generated_lines_by_location()
    {
        var location = _data.SeedLocation("LOC-A", "الموقع أ");
        var other = _data.SeedLocation("LOC-B", "الموقع ب");
        var inScope = _data.SeedAsset("AST-A", locationId: location.Id);
        _data.SeedAsset("AST-B", locationId: other.Id);

        await StartAsync(AssetCountType.Partial, locationId: location.Id);

        var line = _data.Table<AssetCountLine>().ShouldHaveSingleItem();
        line.AssetId.ShouldBe(inScope.Id);
    }

    [Test]
    public async Task Start_filters_the_generated_lines_by_department()
    {
        var department = _data.SeedDepartment("DEP-A", "الإدارة أ");
        var other = _data.SeedDepartment("DEP-B", "الإدارة ب");
        var inScope = _data.SeedAsset("AST-DEP-A", departmentId: department.Id);
        _data.SeedAsset("AST-DEP-B", departmentId: other.Id);

        await StartAsync(AssetCountType.Partial, departmentId: department.Id);

        var line = _data.Table<AssetCountLine>().ShouldHaveSingleItem();
        line.AssetId.ShouldBe(inScope.Id);
        line.SystemDepartmentId.ShouldBe(department.Id);
    }

    [Test]
    public async Task Start_in_a_scope_with_no_assets_creates_the_header_and_no_lines()
    {
        var empty = _data.SeedLocation("LOC-EMPTY", "موقع بلا أصول");

        var result = await StartAsync(AssetCountType.Partial, locationId: empty.Id);

        result.Succeeded.ShouldBeTrue();
        _data.Table<AssetCount>().ShouldHaveSingleItem();
        _data.Table<AssetCountLine>().ShouldBeEmpty();
    }
}
