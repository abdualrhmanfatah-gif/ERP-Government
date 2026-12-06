using ERP_Government.Application.Assets.Depreciation.Commands.PreviewDepreciation;
using ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Depreciation;

/// <summary>
/// FR-116, FR-117 and the <c>RunDepreciation</c> failure contract: one bounded
/// batch per call with visible progress and no duplicated effect, overlapping
/// periods refused, method inputs required, and the balance cap enforced
/// (contracts/use-cases.md §9).
/// </summary>
[TestFixture]
public class DepreciationRunCommandTests
{
    private static readonly DateOnly JanuaryFrom = new(2026, 1, 1);
    private static readonly DateOnly JanuaryTo = new(2026, 1, 31);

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

    // ── Batching, progress, and resumption (FR-116, FR-117) ─────────────────

    [Test]
    public async Task The_run_processes_one_bounded_batch_per_call_with_visible_progress()
    {
        var assets = new List<Asset>();
        for (var i = 0; i < 3; i++)
        {
            var asset = _fixture.Asset($"AST-{i + 1}");
            _fixture.Register(asset.Id, 1000m);
            assets.Add(asset);
        }

        var first = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo,
                BatchSize: 1),
            _ct);

        first.Succeeded.ShouldBeTrue(string.Join(", ", first.Errors));
        first.Value!.ProcessedCount.ShouldBe(1);
        first.Value.RemainingCount.ShouldBe(2);
        first.Value.IsComplete.ShouldBeFalse();

        var second = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: first.Value.AssetOperationId,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo,
                BatchSize: 1),
            _ct);

        second.Succeeded.ShouldBeTrue(string.Join(", ", second.Errors));
        second.Value!.ProcessedCount.ShouldBe(1);
        second.Value.RemainingCount.ShouldBe(1);
        second.Value.IsComplete.ShouldBeFalse();

        var third = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: first.Value.AssetOperationId,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo,
                BatchSize: 1),
            _ct);

        third.Succeeded.ShouldBeTrue(string.Join(", ", third.Errors));
        third.Value!.ProcessedCount.ShouldBe(1);
        third.Value.RemainingCount.ShouldBe(0);
        third.Value.IsComplete.ShouldBeTrue();

        // Re-running a finished batch is a no-op: no duplicated effect.
        var fourth = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: first.Value.AssetOperationId,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo,
                BatchSize: 1),
            _ct);

        fourth.Succeeded.ShouldBeTrue(string.Join(", ", fourth.Errors));
        fourth.Value!.ProcessedCount.ShouldBe(0);
        fourth.Value.RemainingCount.ShouldBe(0);
        fourth.Value.IsComplete.ShouldBeTrue();

        var lines = _fixture.Data.Table<AssetDepreciationLine>();
        lines.Count.ShouldBe(3);
        lines.Select(l => l.AssetId).Distinct().Count().ShouldBe(3);

        // FR-117: batching never lets the operation claim completion.
        var operation = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == first.Value.AssetOperationId);
        operation.Status.ShouldBe(AssetOperationStatus.Draft);
    }

    // ── The failure contract of RunDepreciation ──────────────────────────────

    [Test]
    public async Task An_overlapping_period_for_the_same_asset_is_rejected_without_persisting_anything()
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

        var operationsBefore = _fixture.Data.Context.AssetOperations.Count();
        var linesBefore = _fixture.Data.Table<AssetDepreciationLine>().Count;

        var second = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: new DateOnly(2026, 1, 15),
                PeriodTo: new DateOnly(2026, 2, 28)),
            _ct);

        second.Succeeded.ShouldBeFalse();
        second.Code.ShouldBe(ErrorCodes.Assets.DepreciationOverlappingPeriod);

        _fixture.Data.Context.AssetOperations.Count().ShouldBe(operationsBefore);
        _fixture.Data.Table<AssetDepreciationLine>().Count.ShouldBe(linesBefore);
    }

    [Test]
    public async Task A_units_of_production_asset_without_units_input_fails_the_run()
    {
        var group = _fixture.Group("GRP-UOP");
        group.DepreciationMethod = AssetDepreciationMethod.UnitsOfProduction;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var asset = _fixture.Asset("AST-UOP", group: group);
        _fixture.Register(asset.Id, 1000m);

        var result = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo),
            _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.DepreciationMethodInputMissing);
        _fixture.Data.Table<AssetDepreciationLine>().ShouldBeEmpty();
        _fixture.Data.Context.AssetOperations.ShouldBeEmpty();
    }

    [Test]
    public async Task A_declining_balance_without_a_group_rate_fails_the_run()
    {
        var group = _fixture.Group("GRP-DB");
        group.DepreciationMethod = AssetDepreciationMethod.DecliningBalance;
        group.DepreciationRate = null;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var asset = _fixture.Asset("AST-DB", group: group);
        _fixture.Register(asset.Id, 1000m);

        var result = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo),
            _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.DepreciationMethodInputMissing);
        _fixture.Data.Table<AssetDepreciationLine>().ShouldBeEmpty();
    }

    [Test]
    public async Task An_amount_above_the_depreciable_balance_fails_the_run()
    {
        var group = _fixture.Group("GRP-FAST");
        group.DepreciationMethod = AssetDepreciationMethod.DecliningBalance;
        group.DepreciationRate = 12m;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var asset = _fixture.Asset("AST-FAST", group: group);
        _fixture.Register(asset.Id, 1000m);

        var result = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo),
            _ct);

        // 1000 × 12 × 1/12 = 1000, above the 900 depreciable balance (FR-081).
        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.DepreciationExceedsBalance);
        _fixture.Data.Table<AssetDepreciationLine>().ShouldBeEmpty();
        _fixture.Data.Context.AssetOperations.ShouldBeEmpty();
    }

    [Test]
    public async Task A_window_that_ends_before_it_starts_is_rejected()
    {
        var result = await _fixture.RunHandler.Handle(
            new RunDepreciationCommand(
                AssetOperationId: null,
                PeriodFrom: new DateOnly(2026, 2, 1),
                PeriodTo: new DateOnly(2026, 1, 31)),
            _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.DepreciationPeriodInvalid);
    }

    // ── Preview computes without persisting ─────────────────────────────────

    [Test]
    public async Task Preview_returns_the_computed_lines_without_creating_anything()
    {
        var asset = _fixture.Asset("AST-OK");
        _fixture.Register(asset.Id, 1000m);
        _fixture.Asset("AST-NOT-READY", availableForUseDate: null);

        var result = await _fixture.PreviewHandler.Handle(
            new PreviewDepreciationCommand(
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo),
            _ct);

        result.Succeeded.ShouldBeTrue(string.Join(", ", result.Errors));
        result.Value!.Lines.Count.ShouldBe(1);
        result.Value.Lines.Single().AssetId.ShouldBe(asset.Id);
        result.Value.Lines.Single().Amount.ShouldBe(15m);
        result.Value.SkippedCount.ShouldBe(2);

        _fixture.Data.Context.AssetOperations.ShouldBeEmpty();
        _fixture.Data.Table<AssetDepreciationLine>().ShouldBeEmpty();
    }
}
