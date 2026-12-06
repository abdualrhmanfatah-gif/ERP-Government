using ERP_Government.Application.Assets.Impairments.Commands.AddImpairmentLine;
using ERP_Government.Application.Assets.Impairments.Commands.CreateImpairment;
using ERP_Government.Application.Assets.Impairments.Commands.ExecuteImpairment;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Impairments;

/// <summary>
/// FR-070…FR-074 and the <c>Impairment</c> contract (contracts/use-cases.md §8):
/// the loss snapshot, the non-negative carrying amount, the mandatory reason,
/// and a recovery recorded as a new event that never cancels executed history.
/// </summary>
[TestFixture]
public class ImpairmentRecoveryTests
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
    public async Task Recognising_a_loss_records_the_snapshot_and_posts_the_accumulator()
    {
        var asset = AssetWithBook("AST-1", book: 800m);
        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recognise);

        var added = await AddLineAsync(operation.Id, asset.Id,
            amount: 100m, recoverableAmount: 750m, recoveryCeiling: null,
            reason: "تلف في الوحدة");
        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");
        await ApproveAsync(operation.Id);

        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var line = _fixture.Data.Context.AssetImpairmentLines
            .Where(l => l.AssetId == asset.Id)
            .ToList()
            .ShouldHaveSingleItem();
        line.CarryingAmountBefore.ShouldBe(800m);
        line.AccumulatedImpairmentBefore.ShouldBe(0m);
        line.RecoverableAmount.ShouldBe(750m);
        line.CarryingAmountAfter.ShouldBe(700m);
        line.ReserveImpact.ShouldBe(0m);
        line.SurplusDeficitImpact.ShouldBe(-100m);
        line.Reason.ShouldBe("تلف في الوحدة");

        var posted = _fixture.Data.Context.AssetOperations.Single(o => o.Id == operation.Id);
        posted.Status.ShouldBe(AssetOperationStatus.Approved);
        posted.ExecutedById.ShouldBe(7);

        var request = posted.DomainEvents.OfType<AssetOperationPostingRequested>()
            .ShouldHaveSingleItem();
        request.Effect.ShouldBe(AssetJournalEntryType.Impairment);
        request.Lines.Sum(l => l.Debit).ShouldBe(100m);
        request.Lines.Sum(l => l.Credit).ShouldBe(100m);
        request.Lines.ShouldContain(l => l.Debit == 100m
            && l.AccountId == _fixture.Data.Group.DisposalAccountId);
        request.Lines.ShouldContain(l => l.Credit == 100m
            && l.AccountId == _fixture.Data.Group.AccumulatedImpairmentAccountId);
    }

    [Test]
    public async Task A_recovery_is_a_new_event_and_never_touches_the_executed_loss()
    {
        var asset = AssetWithBook("AST-1", book: 800m);
        var loss = await ExecuteRecognisedLossAsync(asset, amount: 100m);
        // The recorded loss enters the projection's history too, so the
        // recovery's before-value and derived ceiling come from the facts.
        _fixture.Impair(asset.Id, 100m);

        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recover);
        var added = await AddLineAsync(operation.Id, asset.Id,
            amount: 50m, recoverableAmount: 850m, recoveryCeiling: null,
            reason: "استُرد جزء من الخسارة");
        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");
        await ApproveAsync(operation.Id);

        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        // FR-072: the prior loss is history — same status, same executor, same line.
        var prior = _fixture.Data.Context.AssetOperations.Single(o => o.Id == loss.Id);
        prior.Status.ShouldBe(AssetOperationStatus.Approved);
        prior.ExecutedById.ShouldBe(7);
        prior.ReversalOfOperationId.ShouldBeNull();
        var priorLine = _fixture.Data.Context.AssetImpairmentLines
            .Single(l => l.AssetOperationId == loss.Id);
        priorLine.CarryingAmountAfter.ShouldBe(700m);
        priorLine.Amount.ShouldBe(100m);

        // The recovery is a fresh operation pointing at nothing, bounded by the
        // ceiling derived from the recorded history (700 + 50 = 750 ≤ 800).
        var recovery = _fixture.Data.Context.AssetOperations.Single(o => o.Id == operation.Id);
        recovery.ReversalOfOperationId.ShouldBeNull();
        var recoveryLine = _fixture.Data.Context.AssetImpairmentLines
            .Single(l => l.AssetOperationId == operation.Id);
        recoveryLine.CarryingAmountBefore.ShouldBe(700m);
        recoveryLine.CarryingAmountAfter.ShouldBe(750m);
        recoveryLine.AccumulatedImpairmentBefore.ShouldBe(100m);
        recoveryLine.RecoveryCeiling.ShouldBe(800m);

        var request = recovery.DomainEvents.OfType<AssetOperationPostingRequested>()
            .ShouldHaveSingleItem();
        request.Effect.ShouldBe(AssetJournalEntryType.Impairment);
        request.Lines.Sum(l => l.Debit).ShouldBe(50m);
        request.Lines.Sum(l => l.Credit).ShouldBe(50m);
        request.Lines.ShouldContain(l => l.Debit == 50m
            && l.AccountId == _fixture.Data.Group.AccumulatedImpairmentAccountId);
        request.Lines.ShouldContain(l => l.Credit == 50m
            && l.AccountId == _fixture.Data.Group.DisposalAccountId);
    }

    [Test]
    public async Task A_carrying_amount_below_zero_is_refused()
    {
        var asset = AssetWithBook("AST-1", book: 100m);
        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recognise);

        var result = await AddLineAsync(operation.Id, asset.Id,
            amount: 150m, recoverableAmount: 60m, recoveryCeiling: null,
            reason: "عجز كامل");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ImpairmentCarryingAmountNegative);
        _fixture.Data.Context.AssetImpairmentLines
            .Where(l => l.AssetOperationId == operation.Id)
            .ShouldBeEmpty();
    }

    [Test]
    public async Task A_missing_or_whitespace_reason_is_refused()
    {
        var asset = AssetWithBook("AST-1", book: 800m);
        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recognise);

        var added = await AddLineAsync(operation.Id, asset.Id,
            amount: 100m, recoverableAmount: 750m, recoveryCeiling: null,
            reason: "   ");
        added.Succeeded.ShouldBeFalse();
        added.Code.ShouldBe(ErrorCodes.Assets.ImpairmentReasonRequired);

        // The same rule is re-checked at execution (FR-076, contract §8).
        var executed = await ExecuteRecognisedLossAsync(asset, amount: 100m);
        var line = _fixture.Data.Context.AssetImpairmentLines
            .Single(l => l.AssetOperationId == executed.Id);
        line.Reason = " ";
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(executed.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ImpairmentReasonRequired);
    }

    [Test]
    public async Task A_non_positive_amount_is_refused()
    {
        var asset = AssetWithBook("AST-1", book: 800m);
        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recognise);

        var result = await AddLineAsync(operation.Id, asset.Id,
            amount: 0m, recoverableAmount: 800m, recoveryCeiling: null,
            reason: "مبلغ غير صالح");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.ValidationFailed);
    }

    [Test]
    public async Task An_impairment_without_report_details_is_refused()
    {
        var result = await _fixture.CreateImpairmentHandler.Handle(
            new CreateImpairmentCommand(
                AssetImpairmentAction.Recognise,
                AssetImpairmentAssessmentBasis.ValueInUse,
                AssessorName: "",
                ReportNumber: " ",
                ReportDate: default,
                OperationDate: ReportDate),
            _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.ValidationFailed);
        _fixture.Data.Table<AssetImpairment>().ShouldBeEmpty();
    }

    [Test]
    public async Task Execution_requires_an_approved_operation_and_at_least_one_line()
    {
        var asset = AssetWithBook("AST-1", book: 800m);
        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recognise);
        await AddLineAsync(operation.Id, asset.Id,
            amount: 100m, recoverableAmount: 750m, recoveryCeiling: null,
            reason: "تلف في الوحدة");

        var draft = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);
        draft.Succeeded.ShouldBeFalse();
        draft.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);

        var empty = await CreateImpairmentAsync(AssetImpairmentAction.Recognise);
        await ApproveAsync(empty.Id);
        var noLines = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(empty.Id), _ct);
        noLines.Succeeded.ShouldBeFalse();
        noLines.Code.ShouldBe(ErrorCodes.Assets.OperationHasNoLines);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private Asset AssetWithBook(string code, decimal book)
    {
        var asset = _fixture.Asset(code);
        _fixture.Register(asset.Id, book);
        return asset;
    }

    private async Task<AssetOperation> CreateImpairmentAsync(AssetImpairmentAction action)
    {
        var created = await _fixture.CreateImpairmentHandler.Handle(
            new CreateImpairmentCommand(
                action,
                AssetImpairmentAssessmentBasis.ValueInUse,
                AssessorName: "خالد المقيّم",
                ReportNumber: "IMP-2026-01",
                ReportDate: ReportDate,
                OperationDate: ReportDate),
            _ct);

        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        return _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == created.Value!.AssetOperationId);
    }

    private async Task<AssetOperation> ExecuteRecognisedLossAsync(Asset asset, decimal amount)
    {
        var operation = await CreateImpairmentAsync(AssetImpairmentAction.Recognise);
        var added = await AddLineAsync(operation.Id, asset.Id,
            amount: amount, recoverableAmount: 750m, recoveryCeiling: null,
            reason: "تلف في الوحدة");
        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");
        await ApproveAsync(operation.Id);

        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);
        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");
        return operation;
    }

    private Task<Result<int>> AddLineAsync(
        int operationId, int assetId,
        decimal amount, decimal recoverableAmount, decimal? recoveryCeiling,
        string reason, string? notes = null) =>
        _fixture.AddImpairmentLineHandler.Handle(
            new AddImpairmentLineCommand(
                operationId, assetId, amount, recoverableAmount, recoveryCeiling, reason, notes),
            _ct);

    private async Task ApproveAsync(int operationId)
    {
        var operation = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operationId);
        operation.Status = AssetOperationStatus.Approved;
        await _fixture.Data.Context.SaveChangesAsync(_ct);
    }
}
