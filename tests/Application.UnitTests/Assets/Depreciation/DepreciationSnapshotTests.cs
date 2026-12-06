using ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Depreciation;

/// <summary>
/// FR-082, FR-083: a run skips the assets it must not depreciate instead of
/// failing, and the snapshots written into a line are historical facts that a
/// later settings change or a later run never rewrites.
/// </summary>
[TestFixture]
public class DepreciationSnapshotTests
{
    private static readonly DateOnly JanuaryFrom = new(2026, 1, 1);
    private static readonly DateOnly JanuaryTo = new(2026, 1, 31);
    private static readonly DateOnly FebruaryFrom = new(2026, 2, 1);
    private static readonly DateOnly FebruaryTo = new(2026, 2, 28);

    private DepreciationFixture _fixture = null!;
    private CancellationToken _ct;

    [SetUp]
    public void SetUp()
    {
        _fixture = new DepreciationFixture();
        _ct = CancellationToken.None;
    }

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task Skipped_assets_do_not_fail_the_run_and_only_the_eligible_one_gets_a_line()
    {
        var eligible = _fixture.Asset("AST-OK");
        _fixture.Register(eligible.Id, 1000m);

        _fixture.Asset("AST-NOT-READY", availableForUseDate: null);

        var maintenance = _fixture.Asset("AST-MAINT", status: AssetAssetStatus.UnderMaintenance);
        _fixture.Register(maintenance.Id, 1000m);

        var nonDepreciable = _fixture.Asset(
            "AST-FIXED", group: _fixture.Group("GRP-FIXED", isDepreciable: false));
        _fixture.Register(nonDepreciable.Id, 1000m);

        _fixture.Asset("AST-UNREGISTERED");

        var result = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo),
            _ct);

        result.Succeeded.ShouldBeTrue(string.Join(", ", result.Errors));
        result.Value!.ProcessedCount.ShouldBe(1);
        result.Value.SkippedCount.ShouldBe(5);
        result.Value.RemainingCount.ShouldBe(0);
        result.Value.IsComplete.ShouldBeTrue();

        var lines = _fixture.Data.Table<AssetDepreciationLine>();
        lines.Count.ShouldBe(1);
        lines.Single().AssetId.ShouldBe(eligible.Id);

        var operation = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == result.Value.AssetOperationId);
        operation.Status.ShouldNotBe(AssetOperationStatus.Completed);
        operation.OperationType.ShouldBe(AssetOperationType.Depreciation);
    }

    [Test]
    public async Task The_line_carries_the_snapshot_and_amount_of_the_run_that_produced_it()
    {
        var asset = _fixture.Asset("AST-OK");
        _fixture.Register(asset.Id, 1000m);

        var result = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo),
            _ct);

        result.Succeeded.ShouldBeTrue(string.Join(", ", result.Errors));

        var line = _fixture.Data.Table<AssetDepreciationLine>().Single();
        line.Method.ShouldBe(AssetDepreciationMethod.StraightLine);
        line.CalculationFrom.ShouldBe(JanuaryFrom);
        line.CalculationTo.ShouldBe(JanuaryTo);
        line.CarryingAmountBefore.ShouldBe(1000m);
        line.AccumulatedDepreciationBefore.ShouldBe(0m);
        line.ResidualValue.ShouldBe(100m);
        line.RemainingLifeMonths.ShouldBe(60m);
        line.DepreciationRate.ShouldBeNull();
        line.UnitsUsed.ShouldBeNull();
        line.ProrationConvention.ShouldBe(AssetProrationConvention.Monthly);

        // (1000 − 100) × 1 month / 60 remaining months
        line.Amount.ShouldBe(15m);
    }

    [Test]
    public async Task A_later_run_uses_the_new_policy_but_never_rewrites_an_earlier_snapshot()
    {
        var asset = _fixture.Asset("AST-OK");
        _fixture.Register(asset.Id, 1000m);

        var first = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo),
            _ct);
        first.Succeeded.ShouldBeTrue(string.Join(", ", first.Errors));

        var group = _fixture.Data.Group;
        group.ResidualValuePercentage = 0m;
        group.DepreciationMethod = AssetDepreciationMethod.DecliningBalance;
        group.DepreciationRate = 0.20m;
        group.DefaultUsefulLifeYears = 1;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var second = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: FebruaryFrom,
                PeriodTo: FebruaryTo),
            _ct);
        second.Succeeded.ShouldBeTrue(string.Join(", ", second.Errors));
        second.Value!.AssetOperationId.ShouldNotBe(first.Value!.AssetOperationId);

        var lines = _fixture.Data.Table<AssetDepreciationLine>().OrderBy(l => l.Id).ToList();
        lines.Count.ShouldBe(2);

        var january = lines[0];
        january.Method.ShouldBe(AssetDepreciationMethod.StraightLine);
        january.ResidualValue.ShouldBe(100m);
        january.RemainingLifeMonths.ShouldBe(60m);
        january.Amount.ShouldBe(15m);

        var february = lines[1];
        february.Method.ShouldBe(AssetDepreciationMethod.DecliningBalance);
        february.ResidualValue.ShouldBe(0m);
        february.RemainingLifeMonths.ShouldBeNull();
        february.DepreciationRate.ShouldBe(0.20m);

        // 1000 × 0.20 × 1/12, rounded — the carrying amount is unchanged because
        // the January run has not been posted into the projection yet.
        february.Amount.ShouldBe(16.67m);
    }
}
