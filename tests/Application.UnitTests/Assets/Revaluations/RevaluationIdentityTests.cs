using ERP_Government.Application.Assets.Revaluations.Commands.AddRevaluationLine;
using ERP_Government.Application.Assets.Revaluations.Commands.CreateRevaluation;
using ERP_Government.Application.Assets.Revaluations.Commands.ExecuteRevaluation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Revaluations;

/// <summary>
/// FR-064…FR-068 and the <c>Revaluation</c> contract (contracts/use-cases.md §7):
/// the header's mandatory report, group scoping, the book-value identity before
/// and after, the signed difference, and the reserve/surplus split — all
/// re-verified at execution, where the contract puts the failure codes.
/// </summary>
[TestFixture]
public class RevaluationIdentityTests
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
    public async Task Executing_a_valid_revaluation_records_the_snapshots_and_the_split()
    {
        var asset = RegisteredAsset("AST-1", cost: 1000m, depreciation: 200m);
        var operation = await CreateRevaluationAsync();

        // Book before: 1000 − 200 = 800. After: 1400 − 200 = 1200.
        var added = await AddLineAsync(operation.Id, asset.Id,
            newGross: 1400m, newAccumulatedDepreciation: 200m,
            newAccumulatedImpairment: 0m, newBookValue: 1200m);
        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");
        await ApproveAsync(operation.Id);

        var result = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var line = _fixture.Data.Context.AssetRevaluationLines
            .Where(l => l.AssetId == asset.Id)
            .ToList()
            .ShouldHaveSingleItem();
        line.OldGrossAmount.ShouldBe(1000m);
        line.OldAccumulatedDepreciation.ShouldBe(200m);
        line.OldAccumulatedImpairment.ShouldBe(0m);
        line.OldBookValue.ShouldBe(800m);
        line.NewGrossAmount.ShouldBe(1400m);
        line.NewBookValue.ShouldBe(1200m);
        line.RevaluationAmount.ShouldBe(400m);
        line.ReserveImpact.ShouldBe(400m);
        line.SurplusDeficitImpact.ShouldBe(0m);

        var posted = _fixture.Data.Context.AssetOperations.Single(o => o.Id == operation.Id);
        posted.Status.ShouldBe(AssetOperationStatus.Approved);
        posted.ExecutedById.ShouldBe(7);

        var request = posted.DomainEvents.OfType<AssetOperationPostingRequested>()
            .ShouldHaveSingleItem();
        request.Effect.ShouldBe(AssetJournalEntryType.Revaluation);
        request.Lines.Sum(l => l.Debit).ShouldBe(400m);
        request.Lines.Sum(l => l.Credit).ShouldBe(400m);
        request.Lines.ShouldContain(l => l.Debit == 400m
            && l.AccountId == _fixture.Data.Group.AssetAccountId);
        request.Lines.ShouldContain(l => l.Credit == 400m
            && l.AccountId == _fixture.Data.Group.DisposalAccountId);
    }

    [Test]
    public async Task A_line_for_an_asset_outside_the_header_group_is_refused()
    {
        var foreignGroup = _fixture.Group("GRP-002");
        var foreignAsset = _fixture.Asset("AST-FOREIGN", foreignGroup);
        var operation = await CreateRevaluationAsync();

        var result = await AddLineAsync(operation.Id, foreignAsset.Id,
            newGross: 1000m, newAccumulatedDepreciation: 0m,
            newAccumulatedImpairment: 0m, newBookValue: 1000m);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RevaluationAssetGroupMismatch);
        _fixture.Data.Context.AssetRevaluationLines
            .Where(l => l.AssetOperationId == operation.Id)
            .ShouldBeEmpty();
    }

    [Test]
    public async Task A_downward_revaluation_books_the_deficit_not_the_reserve()
    {
        var asset = RegisteredAsset("AST-1", cost: 1000m, depreciation: 200m);
        var operation = await CreateRevaluationAsync();

        // Book before 800, after 700 − 200 = 500: a deficit of 300 (FR-068).
        var added = await AddLineAsync(operation.Id, asset.Id,
            newGross: 700m, newAccumulatedDepreciation: 200m,
            newAccumulatedImpairment: 0m, newBookValue: 500m);
        added.Succeeded.ShouldBeTrue();
        await ApproveAsync(operation.Id);

        var result = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var line = _fixture.Data.Context.AssetRevaluationLines
            .Single(l => l.AssetId == asset.Id);
        line.RevaluationAmount.ShouldBe(-300m);
        line.ReserveImpact.ShouldBe(0m);
        line.SurplusDeficitImpact.ShouldBe(-300m);

        var request = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operation.Id)
            .DomainEvents.OfType<AssetOperationPostingRequested>()
            .ShouldHaveSingleItem();
        request.Lines.Sum(l => l.Debit).ShouldBe(300m);
        request.Lines.Sum(l => l.Credit).ShouldBe(300m);
        request.Lines.ShouldContain(l => l.Credit == 300m
            && l.AccountId == _fixture.Data.Group.AssetAccountId);
        request.Lines.ShouldContain(l => l.Debit == 300m
            && l.AccountId == _fixture.Data.Group.DisposalAccountId);
    }

    [Test]
    public async Task A_new_book_value_that_contradicts_the_snapshot_is_refused()
    {
        var asset = RegisteredAsset("AST-1", cost: 1000m, depreciation: 200m);
        var operation = await CreateRevaluationAsync();

        // 1400 − 200 − 0 = 1200, but 1100 is offered: identity broken (FR-067).
        var result = await AddLineAsync(operation.Id, asset.Id,
            newGross: 1400m, newAccumulatedDepreciation: 200m,
            newAccumulatedImpairment: 0m, newBookValue: 1100m);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RevaluationBookValueMismatch);
        _fixture.Data.Context.AssetRevaluationLines
            .Where(l => l.AssetOperationId == operation.Id)
            .ShouldBeEmpty();
    }

    [Test]
    public async Task Execution_refuses_a_persisted_line_whose_amount_breaks_the_identity()
    {
        var asset = RegisteredAsset("AST-1", cost: 1000m, depreciation: 200m);
        var operation = await CreateRevaluationAsync();
        var added = await AddLineAsync(operation.Id, asset.Id,
            newGross: 1400m, newAccumulatedDepreciation: 200m,
            newAccumulatedImpairment: 0m, newBookValue: 1200m);
        added.Succeeded.ShouldBeTrue();
        await ApproveAsync(operation.Id);

        // Tamper past the handler: the snapshots still satisfy the identity, only
        // the stored difference is wrong (FR-067, contract failure code).
        var line = _fixture.Data.Context.AssetRevaluationLines
            .Single(l => l.AssetOperationId == operation.Id);
        line.RevaluationAmount = 999m;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var result = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RevaluationAmountMismatch);
        _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operation.Id).DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public async Task Execution_refuses_a_persisted_line_whose_snapshots_break_the_identity()
    {
        var asset = RegisteredAsset("AST-1", cost: 1000m, depreciation: 200m);
        var operation = await CreateRevaluationAsync();
        var added = await AddLineAsync(operation.Id, asset.Id,
            newGross: 1400m, newAccumulatedDepreciation: 200m,
            newAccumulatedImpairment: 0m, newBookValue: 1200m);
        added.Succeeded.ShouldBeTrue();
        await ApproveAsync(operation.Id);

        var line = _fixture.Data.Context.AssetRevaluationLines
            .Single(l => l.AssetOperationId == operation.Id);
        line.NewBookValue = 1150m;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var result = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RevaluationBookValueMismatch);
    }

    [Test]
    public async Task A_revaluation_without_report_details_is_refused()
    {
        var result = await _fixture.CreateRevaluationHandler.Handle(
            new CreateRevaluationCommand(
                _fixture.Data.Group.Id,
                AssetRevaluationMeasurementBasis.FairValue,
                AssetAccumulatedAmountsTreatment.RestateGross,
                AppraiserName: " ",
                ReportNumber: "",
                ReportDate: default,
                OperationDate: ReportDate),
            _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RevaluationReportRequired);
        _fixture.Data.Table<AssetRevaluation>().ShouldBeEmpty();
    }

    [Test]
    public async Task Execution_without_lines_is_refused()
    {
        var operation = await CreateRevaluationAsync();
        await ApproveAsync(operation.Id);

        var result = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationHasNoLines);
    }

    [Test]
    public async Task Execution_requires_an_approved_operation()
    {
        var asset = RegisteredAsset("AST-1", cost: 1000m, depreciation: 200m);
        var operation = await CreateRevaluationAsync();
        await AddLineAsync(operation.Id, asset.Id,
            newGross: 1400m, newAccumulatedDepreciation: 200m,
            newAccumulatedImpairment: 0m, newBookValue: 1200m);

        var draft = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);
        draft.Succeeded.ShouldBeFalse();
        draft.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);

        var cancelled = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operation.Id);
        cancelled.Status = AssetOperationStatus.Cancelled;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var cancelledResult = await _fixture.ExecuteRevaluationHandler.Handle(
            new ExecuteRevaluationCommand(operation.Id), _ct);
        cancelledResult.Succeeded.ShouldBeFalse();
        cancelledResult.Code.ShouldBe(ErrorCodes.Assets.OperationCancelled);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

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

    private Task<Result<int>> AddLineAsync(
        int operationId, int assetId,
        decimal newGross, decimal newAccumulatedDepreciation,
        decimal newAccumulatedImpairment, decimal newBookValue) =>
        _fixture.AddRevaluationLineHandler.Handle(
            new AddRevaluationLineCommand(
                operationId, assetId, newGross, newAccumulatedDepreciation,
                newAccumulatedImpairment, newBookValue),
            _ct);

    private async Task ApproveAsync(int operationId)
    {
        var operation = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operationId);
        operation.Status = AssetOperationStatus.Approved;
        await _fixture.Data.Context.SaveChangesAsync(_ct);
    }
}
