using ERP_Government.Application.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Revaluations;

/// <summary>
/// T130 / FR-069, FR-075: the valuation projection learns the revaluation and
/// impairment blocks — completed lines reach the §18 signed sum through
/// <c>AssetValuationService</c>, Draft contributions do not, and an
/// effective-dated read cannot see a later movement (FR-045a).
/// </summary>
[TestFixture]
public class ValuationProjectionEffectTests
{
    private static readonly DateOnly OperationDate = new(2026, 1, 15);

    private ValuationOperationFixture _fixture = null!;
    private AssetValuationService _valuations = null!;
    private CancellationToken _ct;

    [SetUp]
    public void SetUp()
    {
        _fixture = new ValuationOperationFixture();
        _valuations = new AssetValuationService(_fixture.Data.Context);
        _ct = CancellationToken.None;
    }

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task A_completed_revaluation_line_reaches_the_projection()
    {
        var asset = _fixture.Asset("AST-1");
        var operation = _fixture.Data.Operation(type: AssetOperationType.Revaluation);
        _fixture.Data.Seed(RevaluationHeader(operation));
        _fixture.Data.Seed(RevaluationLine(operation, asset, amount: 400m));
        await CompleteAsync(operation);

        var valuation = await _valuations.GetValueAsync(asset.Id, null, _ct);

        valuation.NetRevaluation.ShouldBe(400m);
    }

    [Test]
    public async Task An_approved_revaluation_contributes_nothing()
    {
        var asset = _fixture.Asset("AST-1");
        var operation = _fixture.Data.Operation(type: AssetOperationType.Revaluation);
        _fixture.Data.Seed(RevaluationHeader(operation));
        _fixture.Data.Seed(RevaluationLine(operation, asset, amount: 400m));
        operation.Status = AssetOperationStatus.Approved;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var valuation = await _valuations.GetValueAsync(asset.Id, null, _ct);

        valuation.NetRevaluation.ShouldBe(0m);
    }

    [Test]
    public async Task A_completed_impairment_loss_reaches_the_projection()
    {
        var asset = _fixture.Asset("AST-1");
        var operation = _fixture.Data.Operation(type: AssetOperationType.Impairment);
        _fixture.Data.Seed(ImpairmentHeader(operation, AssetImpairmentAction.Recognise));
        _fixture.Data.Seed(ImpairmentLine(operation, asset, amount: 100m, after: 700m));
        await CompleteAsync(operation);

        var valuation = await _valuations.GetValueAsync(asset.Id, null, _ct);

        valuation.AccumulatedImpairment.ShouldBe(100m);
    }

    [Test]
    public async Task A_completed_recovery_reduces_the_accumulated_impairment()
    {
        var asset = _fixture.Asset("AST-1");
        var operation = _fixture.Data.Operation(type: AssetOperationType.Impairment);
        _fixture.Data.Seed(ImpairmentHeader(operation, AssetImpairmentAction.Recover));
        _fixture.Data.Seed(ImpairmentLine(operation, asset, amount: 40m, after: 840m));
        await CompleteAsync(operation);

        var valuation = await _valuations.GetValueAsync(asset.Id, null, _ct);

        valuation.AccumulatedImpairment.ShouldBe(-40m);
    }

    [Test]
    public async Task An_effective_dated_read_splits_at_the_operation_date()
    {
        var asset = _fixture.Asset("AST-1");
        var operation = _fixture.Data.Operation(type: AssetOperationType.Revaluation);
        operation.OperationDate = OperationDate;
        _fixture.Data.Seed(RevaluationHeader(operation));
        _fixture.Data.Seed(RevaluationLine(operation, asset, amount: 400m));
        await CompleteAsync(operation);

        var before = await _valuations.GetValueAsync(
            asset.Id, OperationDate.AddDays(-1), _ct);
        var at = await _valuations.GetValueAsync(asset.Id, OperationDate, _ct);

        before.NetRevaluation.ShouldBe(0m);
        at.NetRevaluation.ShouldBe(400m);
    }

    [Test]
    public async Task A_completed_revaluation_reversal_cancels_both_assets()
    {
        var assetA = _fixture.Asset("AST-A");
        var assetB = _fixture.Asset("AST-B");
        var original = _fixture.Data.Operation(type: AssetOperationType.Revaluation);
        _fixture.Data.Seed(RevaluationHeader(original));
        _fixture.Data.Seed(RevaluationLine(original, assetA, amount: 400m));
        _fixture.Data.Seed(RevaluationLine(original, assetB, amount: 600m, lineNumber: 2));
        await CompleteAsync(original);

        var reversal = _fixture.Data.Operation(type: AssetOperationType.Revaluation);
        reversal.ReversalOfOperationId = original.Id;
        await _fixture.Data.Context.SaveChangesAsync(_ct);
        original.Status = AssetOperationStatus.Reversed;
        await _fixture.Data.Context.SaveChangesAsync(_ct);
        await CompleteAsync(reversal);

        var valuationA = await _valuations.GetValueAsync(assetA.Id, null, _ct);
        var valuationB = await _valuations.GetValueAsync(assetB.Id, null, _ct);

        valuationA.NetRevaluation.ShouldBe(0m);
        valuationB.NetRevaluation.ShouldBe(0m);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task CompleteAsync(AssetOperation operation)
    {
        operation.Status = AssetOperationStatus.Completed;
        await _fixture.Data.Context.SaveChangesAsync(_ct);
    }

    private AssetRevaluation RevaluationHeader(AssetOperation operation) =>
        new()
        {
            AssetOperationId = operation.Id,
            AssetGroupId = _fixture.Data.Group.Id,
            MeasurementBasis = AssetRevaluationMeasurementBasis.FairValue,
            AccumulatedAmountsTreatment = AssetAccumulatedAmountsTreatment.RestateGross,
            AppraiserName = "محمد المثمن",
            ReportNumber = "REV-2026-01",
            ReportDate = OperationDate
        };

    private static AssetRevaluationLine RevaluationLine(
        AssetOperation operation, Asset asset, decimal amount, int lineNumber = 1) =>
        new()
        {
            AssetOperationId = operation.Id,
            LineNumber = lineNumber,
            AssetId = asset.Id,
            OldGrossAmount = 1000m,
            OldAccumulatedDepreciation = 200m,
            OldAccumulatedImpairment = 0m,
            OldBookValue = 800m,
            NewGrossAmount = 1400m,
            NewAccumulatedDepreciation = 200m,
            NewAccumulatedImpairment = 0m,
            NewBookValue = 800m + amount,
            RevaluationAmount = amount,
            ReserveImpact = amount,
            SurplusDeficitImpact = 0m
        };

    private static AssetImpairment ImpairmentHeader(
        AssetOperation operation, AssetImpairmentAction action) =>
        new()
        {
            AssetOperationId = operation.Id,
            ImpairmentAction = action,
            AssessmentBasis = AssetImpairmentAssessmentBasis.ValueInUse,
            AssessorName = "خالد المقيّم",
            ReportNumber = "IMP-2026-01",
            ReportDate = OperationDate
        };

    private static AssetImpairmentLine ImpairmentLine(
        AssetOperation operation, Asset asset, decimal amount, decimal after) =>
        new()
        {
            AssetOperationId = operation.Id,
            LineNumber = 1,
            AssetId = asset.Id,
            CarryingAmountBefore = 800m,
            AccumulatedImpairmentBefore = 0m,
            RecoverableAmount = 750m,
            Amount = amount,
            CarryingAmountAfter = after,
            RecoveryCeiling = null,
            ReserveImpact = 0m,
            SurplusDeficitImpact = -amount,
            Reason = "تقييم منخفض"
        };
}
