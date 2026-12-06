using ERP_Government.Application.Assets.Impairments.Commands.AddImpairmentLine;
using ERP_Government.Application.Assets.Impairments.Commands.CreateImpairment;
using ERP_Government.Application.Assets.Impairments.Commands.ExecuteImpairment;
using ERP_Government.Application.Assets.Revaluations.Commands.AddRevaluationLine;
using ERP_Government.Application.Assets.Revaluations.Commands.CreateRevaluation;
using ERP_Government.Application.Assets.Revaluations.Commands.ExecuteRevaluation;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Revaluations;

/// <summary>
/// FR-068/FR-074 and R24: the reserve/surplus split the headers display is the
/// same money the ledger legs carry. Whatever the residual lands on (the group's
/// disposal account under FR-006's wiring), the recorded impacts must sum to the
/// signed book change and the balancing leg must carry its negation.
/// </summary>
[TestFixture]
public class ValuationPolicyLedgerEquivalenceTests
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
    public async Task An_upward_revaluation_carries_the_reserve_on_the_balancing_leg()
    {
        var asset = RegisteredAsset("AST-1", cost: 1000m, depreciation: 200m);
        var operation = await CreateRevaluationAsync();
        await AddRevaluationLineAsync(operation.Id, asset.Id,
            newGross: 1400m, newAccumulatedDepreciation: 200m,
            newAccumulatedImpairment: 0m, newBookValue: 1200m);
        await ApproveAsync(operation.Id);
        (await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct)).Succeeded.ShouldBeTrue();

        var line = _fixture.Data.Context.AssetRevaluationLines.Single();
        line.RevaluationAmount.ShouldBe(line.ReserveImpact + line.SurplusDeficitImpact);
        line.RevaluationAmount.ShouldBe(400m);

        var disposalNet = DisposalLegNet(operation.Id);
        disposalNet.ShouldBe(-(line.ReserveImpact + line.SurplusDeficitImpact));
    }

    [Test]
    public async Task A_downward_revaluation_carries_the_deficit_on_the_balancing_leg()
    {
        var asset = RegisteredAsset("AST-1", cost: 1000m, depreciation: 200m);
        var operation = await CreateRevaluationAsync();
        await AddRevaluationLineAsync(operation.Id, asset.Id,
            newGross: 700m, newAccumulatedDepreciation: 200m,
            newAccumulatedImpairment: 0m, newBookValue: 500m);
        await ApproveAsync(operation.Id);
        (await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct)).Succeeded.ShouldBeTrue();

        var line = _fixture.Data.Context.AssetRevaluationLines.Single();
        line.RevaluationAmount.ShouldBe(line.ReserveImpact + line.SurplusDeficitImpact);
        line.SurplusDeficitImpact.ShouldBe(-300m);

        var disposalNet = DisposalLegNet(operation.Id);
        disposalNet.ShouldBe(-(line.ReserveImpact + line.SurplusDeficitImpact));
    }

    [Test]
    public async Task A_recognised_loss_carries_the_deficit_on_the_balancing_leg()
    {
        var asset = RegisteredAsset("AST-1", cost: 800m, depreciation: 0m);
        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recognise);
        await AddImpairmentLineAsync(operation.Id, asset.Id,
            amount: 100m, recoverableAmount: 750m, reason: "انخفاض القيمة");
        await ApproveAsync(operation.Id);
        (await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct)).Succeeded.ShouldBeTrue();

        var line = _fixture.Data.Context.AssetImpairmentLines.Single();
        line.CarryingAmountAfter.ShouldBe(line.CarryingAmountBefore
            + line.ReserveImpact + line.SurplusDeficitImpact);
        line.SurplusDeficitImpact.ShouldBe(-100m);

        var disposalNet = DisposalLegNet(operation.Id);
        disposalNet.ShouldBe(-(line.ReserveImpact + line.SurplusDeficitImpact));
    }

    [Test]
    public async Task A_recovery_carries_the_reserve_on_the_balancing_leg()
    {
        var asset = RegisteredAsset("AST-1", cost: 800m, depreciation: 0m);
        _fixture.Impair(asset.Id, 100m);
        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recover);
        await AddImpairmentLineAsync(operation.Id, asset.Id,
            amount: 50m, recoverableAmount: 850m, reason: "استرداد جزئي");
        await ApproveAsync(operation.Id);
        (await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct)).Succeeded.ShouldBeTrue();

        var line = _fixture.Data.Context.AssetImpairmentLines.Single();
        line.CarryingAmountAfter.ShouldBe(line.CarryingAmountBefore
            + line.ReserveImpact + line.SurplusDeficitImpact);
        line.ReserveImpact.ShouldBe(50m);

        var disposalNet = DisposalLegNet(operation.Id);
        disposalNet.ShouldBe(-(line.ReserveImpact + line.SurplusDeficitImpact));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The signed amount (debits − credits) the produced entry places on the
    /// balancing disposal account — the money the read model's split answers for.
    /// </summary>
    private decimal DisposalLegNet(int operationId)
    {
        var request = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operationId)
            .DomainEvents.OfType<AssetOperationPostingRequested>()
            .ShouldHaveSingleItem();
        return request.Lines
            .Where(l => l.AccountId == _fixture.Data.Group.DisposalAccountId)
            .Sum(l => l.Debit - l.Credit);
    }

    private Asset RegisteredAsset(string code, decimal cost, decimal depreciation)
    {
        var asset = _fixture.Asset(code);
        _fixture.Register(asset.Id, cost);
        if (depreciation > 0m)
            _fixture.Depreciate(asset.Id, depreciation, operationDate: new DateOnly(2026, 1, 10));
        return asset;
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

    private async Task<AssetOperation> CreateImpairmentAsync(AssetImpairmentAction action)
    {
        var created = await _fixture.CreateImpairmentHandler.Handle(
            new CreateImpairmentCommand(
                action,
                AssetImpairmentAssessmentBasis.FairValueLessCosts,
                AssessorName: "خالد المقيّم",
                ReportNumber: "IMP-2026-01",
                ReportDate: ReportDate,
                OperationDate: ReportDate),
            _ct);
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        return _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == created.Value!.AssetOperationId);
    }

    private async Task AddRevaluationLineAsync(
        int operationId, int assetId,
        decimal newGross, decimal newAccumulatedDepreciation,
        decimal newAccumulatedImpairment, decimal newBookValue)
    {
        var result = await _fixture.AddRevaluationLineHandler.Handle(
            new AddRevaluationLineCommand(
                operationId, assetId, newGross, newAccumulatedDepreciation,
                newAccumulatedImpairment, newBookValue),
            _ct);
        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");
    }

    private async Task AddImpairmentLineAsync(
        int operationId, int assetId, decimal amount, decimal recoverableAmount, string reason)
    {
        var result = await _fixture.AddImpairmentLineHandler.Handle(
            new AddImpairmentLineCommand(
                operationId, assetId, amount, recoverableAmount, null, reason),
            _ct);
        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");
    }

    private async Task ApproveAsync(int operationId)
    {
        var operation = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operationId);
        operation.Status = AssetOperationStatus.Approved;
        await _fixture.Data.Context.SaveChangesAsync(_ct);
    }
}
