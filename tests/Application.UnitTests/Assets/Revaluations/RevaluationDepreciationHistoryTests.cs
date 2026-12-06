using ERP_Government.Application.Assets.Revaluations.Commands.AddRevaluationLine;
using ERP_Government.Application.Assets.Revaluations.Commands.CreateRevaluation;
using ERP_Government.Application.Assets.Revaluations.Commands.ExecuteRevaluation;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Revaluations;

/// <summary>
/// FR-069: a revaluation never recomputes executed depreciation history — the
/// frozen line rows and the operations behind them stay byte-identical, while the
/// new value is what a future calculation runs on (FR-075's propagation clause).
/// </summary>
[TestFixture]
public class RevaluationDepreciationHistoryTests
{
    private static readonly DateOnly ReportDate = new(2026, 1, 15);

    private ValuationOperationFixture _fixture = null!;
    private CancellationToken _ct;

    [SetUp]
    public void SetUp()
    {
        _fixture = new ValuationOperationFixture();
        _ct = CancellationToken.None;
    }

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task Executing_a_revaluation_leaves_every_frozen_depreciation_fact_untouched()
    {
        var asset = _fixture.Asset("AST-1");
        _fixture.Register(asset.Id, 1000m);
        _fixture.Depreciate(asset.Id, 200m, operationDate: new DateOnly(2026, 1, 10));

        var frozen = Snapshot(SeedDepreciatedJanuary(asset));

        var operation = await CreateRevaluationAsync();
        var added = await _fixture.AddRevaluationLineHandler.Handle(
            new AddRevaluationLineCommand(
                operation.Id, asset.Id,
                NewGrossAmount: 1400m,
                NewAccumulatedDepreciation: 200m,
                NewAccumulatedImpairment: 0m,
                NewBookValue: 1200m),
            _ct);
        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");
        await ApproveAsync(operation.Id);

        var result = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);
        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        // FR-069: the historical charge, its window, and its snapshots are frozen.
        var after = _fixture.Data.Context.AssetDepreciationLines
            .Where(l => l.AssetId == asset.Id)
            .ToList()
            .ShouldHaveSingleItem();
        after.Amount.ShouldBe(frozen.Amount);
        after.CarryingAmountBefore.ShouldBe(frozen.CarryingAmountBefore);
        after.AccumulatedDepreciationBefore.ShouldBe(frozen.AccumulatedDepreciationBefore);
        after.CalculationFrom.ShouldBe(frozen.CalculationFrom);
        after.CalculationTo.ShouldBe(frozen.CalculationTo);
        after.RemainingLifeMonths.ShouldBe(frozen.RemainingLifeMonths);

        var depreciationOperation = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == _historyAssetOperationId);
        depreciationOperation.Status.ShouldBe(AssetOperationStatus.Completed);
        depreciationOperation.ExecutedById.ShouldBeNull();
    }

    [Test]
    public async Task The_new_value_drives_the_next_charge_while_the_frozen_charge_stays()
    {
        var asset = _fixture.Asset("AST-1");
        _fixture.Register(asset.Id, 1000m);
        _fixture.Depreciate(asset.Id, 200m, operationDate: new DateOnly(2026, 1, 10));
        SeedDepreciatedJanuary(asset);

        var operation = await CreateRevaluationAsync();
        await _fixture.AddRevaluationLineHandler.Handle(
            new AddRevaluationLineCommand(
                operation.Id, asset.Id,
                NewGrossAmount: 1400m,
                NewAccumulatedDepreciation: 200m,
                NewAccumulatedImpairment: 0m,
                NewBookValue: 1200m),
            _ct);
        await ApproveAsync(operation.Id);
        var executed = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);
        executed.Succeeded.ShouldBeTrue($"{executed.Code}: {string.Join(", ", executed.Errors)}");

        // The revalued book value and the UNCHANGED accumulated depreciation are
        // what the next window runs on — the history is read, never rewritten.
        var revalued = _fixture.Data.Context.AssetRevaluationLines
            .Single(l => l.AssetId == asset.Id);
        var valuation = await _fixture.Valuations.GetValueAsync(asset.Id, null, _ct);
        valuation.AccumulatedDepreciation.ShouldBe(200m);

        var next = DepreciationCalculator.Calculate(new DepreciationCalculationRequest(
            AssetDepreciationMethod.StraightLine,
            CalculationFrom: new DateOnly(2026, 2, 1),
            CalculationTo: new DateOnly(2026, 2, 28),
            CarryingAmountBefore: revalued.NewBookValue,
            AccumulatedDepreciationBefore: valuation.AccumulatedDepreciation,
            ResidualValue: 100m,
            Inputs: new DepreciationMethodInputs(RemainingLifeMonths: 48m)));

        next.Amount.ShouldNotBe(15m);
        next.Amount.ShouldBe(22.92m); // (1200 − 100) / 48, rounded to the filang
        next.CarryingAmountBefore.ShouldBe(1200m);
        next.AccumulatedDepreciationBefore.ShouldBe(200m);

        _fixture.Data.Context.AssetDepreciationLines
            .Single(l => l.AssetId == asset.Id).Amount.ShouldBe(15m);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private int _historyAssetOperationId;

    private static (
        decimal Amount,
        decimal CarryingAmountBefore,
        decimal AccumulatedDepreciationBefore,
        DateOnly CalculationFrom,
        DateOnly CalculationTo,
        decimal? RemainingLifeMonths) Snapshot(AssetDepreciationLine line) =>
        (line.Amount, line.CarryingAmountBefore, line.AccumulatedDepreciationBefore,
         line.CalculationFrom, line.CalculationTo, line.RemainingLifeMonths);

    private AssetDepreciationLine SeedDepreciatedJanuary(Asset asset)
    {
        var operation = _fixture.Data.Operation(
            type: AssetOperationType.Depreciation,
            status: AssetOperationStatus.Completed);

        // The January charge predates the revaluation report; the guard reads the
        // operation's own date, so it must match the window the line describes.
        operation.OperationDate = new DateOnly(2026, 1, 10);
        _fixture.Data.Context.SaveChanges();
        _historyAssetOperationId = operation.Id;

        var line = new AssetDepreciationLine
        {
            AssetOperationId = operation.Id,
            LineNumber = 1,
            AssetId = asset.Id,
            Method = AssetDepreciationMethod.StraightLine,
            CalculationFrom = new DateOnly(2026, 1, 1),
            CalculationTo = new DateOnly(2026, 1, 31),
            CarryingAmountBefore = 1000m,
            AccumulatedDepreciationBefore = 0m,
            ResidualValue = 100m,
            RemainingLifeMonths = 60m,
            ProrationConvention = AssetProrationConvention.Monthly,
            Amount = 15m
        };

        _fixture.Data.Seed(line);
        return line;
    }

    private async Task<AssetOperation> CreateRevaluationAsync()
    {
        var created = await _fixture.CreateRevaluationHandler.Handle(
            new CreateRevaluationCommand(
                _fixture.Data.Group.Id,
                AssetRevaluationMeasurementBasis.FairValue,
                AssetAccumulatedAmountsTreatment.RestateGross,
                AppraiserName: "محمد المثمن",
                ReportNumber: "REV-2026-01",
                ReportDate: ReportDate,
                OperationDate: ReportDate),
            _ct);
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");

        return _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == created.Value!.AssetOperationId);
    }

    private async Task ApproveAsync(int operationId)
    {
        var operation = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operationId);
        operation.Status = AssetOperationStatus.Approved;
        await _fixture.Data.Context.SaveChangesAsync(_ct);
    }
}
