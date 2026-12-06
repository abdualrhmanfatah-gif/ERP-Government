using ERP_Government.Application.Assets.Impairments.Commands.AddImpairmentLine;
using ERP_Government.Application.Assets.Impairments.Commands.CreateImpairment;
using ERP_Government.Application.Assets.Impairments.Commands.ExecuteImpairment;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Impairments;

/// <summary>
/// FR-073, FR-075/FR-075a, research D22 and R23: the ceiling is <b>derived on
/// the server</b> from the asset's recorded history — the carrying value without
/// the accumulated impairment — and it caps the carrying value <b>after</b> the
/// recovery, not the recovery amount. The 80/30/100 case is rejected, a landing
/// exactly on the ceiling accepted, and a client-stated ceiling is never
/// trusted. The re-derivation happens again at execution.
/// </summary>
[TestFixture]
public class RecoveryCeilingTests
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

    [TestCase(100, 20, 30, false, 110)] // the regression this correction exists for
    [TestCase(100, 30, 30, true, 100)]  // exactly on the ceiling — accepted
    [TestCase(100, 50, 20, true, 70)]   // ordinary recovery
    [TestCase(40, 0, 50, false, 90)]    // above the recorded gross — rejected
    public async Task The_derived_ceiling_bounds_the_carrying_value_after_the_recovery(
        int gross, int recordedImpairment, int recovery, bool accepted, int carryingAfter)
    {
        var asset = AssetWithHistory("AST-1", gross, recordedImpairment);
        var operation = await CreateRecoverAsync();

        // The client states no ceiling; the server derives it (R23).
        var added = await AddLineAsync(operation.Id, asset.Id,
            amount: recovery, recoverableAmount: gross - recordedImpairment,
            recoveryCeiling: null, reason: "استرداد جزئي");

        if (!accepted)
        {
            added.Succeeded.ShouldBeFalse();
            added.Code.ShouldBe(ErrorCodes.Assets.ImpairmentRecoveryExceedsCeiling);
            return;
        }

        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");
        _fixture.Data.Context.AssetImpairmentLines
            .Single(l => l.AssetOperationId == operation.Id)
            .RecoveryCeiling.ShouldBe((decimal)gross);
        await ApproveAsync(operation.Id);

        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");
        var line = _fixture.Data.Context.AssetImpairmentLines
            .Single(l => l.AssetOperationId == operation.Id);
        line.CarryingAmountAfter.ShouldBe(carryingAfter);
        line.RecoveryCeiling.ShouldBe((decimal)gross);
    }

    [Test]
    public async Task The_clients_stated_ceiling_is_ignored()
    {
        var asset = AssetWithHistory("AST-1", gross: 100, recordedImpairment: 20);
        var operation = await CreateRecoverAsync();

        // A fabricated ceiling of 999 cannot loosen the derived bound of 100.
        var added = await AddLineAsync(operation.Id, asset.Id,
            amount: 30, recoverableAmount: 80, recoveryCeiling: 999m,
            reason: "استرداد جزئي");

        added.Succeeded.ShouldBeFalse();
        added.Code.ShouldBe(ErrorCodes.Assets.ImpairmentRecoveryExceedsCeiling);
        _fixture.Data.Context.AssetImpairmentLines
            .Where(l => l.AssetOperationId == operation.Id)
            .ShouldBeEmpty();
    }

    [Test]
    public async Task Execution_rederives_the_ceiling_from_the_live_history()
    {
        var asset = AssetWithHistory("AST-1", gross: 100, recordedImpairment: 30);
        var operation = await CreateRecoverAsync();

        // 70 + 30 = 100, exactly on the derived ceiling: accepted at entry.
        var added = await AddLineAsync(operation.Id, asset.Id,
            amount: 30, recoverableAmount: 70, recoveryCeiling: null,
            reason: "استرداد جزئي");
        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");
        await ApproveAsync(operation.Id);

        // History moved after approval: depreciation raised the accumulated
        // amount, so the live ceiling (50) is below the recorded after (100).
        // The date stays inside the operation's as-of window.
        _fixture.Depreciate(asset.Id, 50, operationDate: new DateOnly(2026, 1, 14));

        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ImpairmentRecoveryExceedsCeiling);
        _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operation.Id).DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public async Task A_persisted_recovery_without_a_ceiling_is_refused()
    {
        var asset = AssetWithHistory("AST-1", gross: 100, recordedImpairment: 20);
        var operation = await CreateRecoverAsync();
        await ApproveAsync(operation.Id);

        // Tamper past the handler: a recovery row without any ceiling is refused
        // even though the live derivation would allow it (FR-075, D22).
        _fixture.Data.Seed(new AssetImpairmentLine
        {
            AssetOperationId = operation.Id,
            LineNumber = 1,
            AssetId = asset.Id,
            CarryingAmountBefore = 80m,
            AccumulatedImpairmentBefore = 20m,
            RecoverableAmount = 80m,
            Amount = 20m,
            CarryingAmountAfter = 100m,
            RecoveryCeiling = null,
            ReserveImpact = 20m,
            SurplusDeficitImpact = 0m,
            Reason = "استرداد جزئي"
        });

        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ImpairmentRecoveryCeilingRequired);
    }

    [Test]
    public async Task Execution_refuses_a_persisted_recovery_over_the_ceiling()
    {
        var asset = AssetWithHistory("AST-1", gross: 100, recordedImpairment: 20);
        var operation = await CreateRecoverAsync();
        await ApproveAsync(operation.Id);

        // 80 + 30 = 110 against a ceiling of 100: rejected (SC-027).
        _fixture.Data.Seed(RecoveryLine(operation, asset,
            carryingAmountAfter: 110, recoveryCeiling: 100));

        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ImpairmentRecoveryExceedsCeiling);
        _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operation.Id).DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public async Task A_recognition_line_needs_no_ceiling()
    {
        var asset = AssetWithHistory("AST-1", gross: 100, recordedImpairment: 20);
        var operation = await CreateRecogniseAsync();

        var added = await AddLineAsync(operation.Id, asset.Id,
            amount: 30, recoverableAmount: 50, recoveryCeiling: null,
            reason: "انخفاض القيمة");
        added.Succeeded.ShouldBeTrue($"{added.Code}: {string.Join(", ", added.Errors)}");

        await ApproveAsync(operation.Id);
        var result = await _fixture.ExecuteImpairmentHandler.Handle(
            new ExecuteImpairmentCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");
        _fixture.Data.Context.AssetImpairmentLines
            .Single(l => l.AssetOperationId == operation.Id)
            .RecoveryCeiling.ShouldBeNull();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private Asset AssetWithHistory(string code, decimal gross, decimal recordedImpairment)
    {
        var asset = _fixture.Asset(code);
        _fixture.Register(asset.Id, gross);
        if (recordedImpairment > 0m)
            _fixture.Impair(asset.Id, recordedImpairment);
        return asset;
    }

    private Task<AssetOperation> CreateRecoverAsync() =>
        CreateImpairmentAsync(AssetImpairmentAction.Recover);

    private Task<AssetOperation> CreateRecogniseAsync() =>
        CreateImpairmentAsync(AssetImpairmentAction.Recognise);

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

    private Task<Result<int>> AddLineAsync(
        int operationId, int assetId,
        decimal amount, decimal recoverableAmount, decimal? recoveryCeiling,
        string reason) =>
        _fixture.AddImpairmentLineHandler.Handle(
            new AddImpairmentLineCommand(
                operationId, assetId, amount, recoverableAmount, recoveryCeiling, reason),
            _ct);

    private AssetImpairmentLine RecoveryLine(
        AssetOperation operation, Asset asset,
        decimal carryingAmountAfter, decimal? recoveryCeiling) =>
        new()
        {
            AssetOperationId = operation.Id,
            LineNumber = _fixture.Data.Context.AssetImpairmentLines
                .Count(l => l.AssetOperationId == operation.Id) + 1,
            AssetId = asset.Id,
            CarryingAmountBefore = 80m,
            AccumulatedImpairmentBefore = 20m,
            RecoverableAmount = 80m,
            Amount = 30m,
            CarryingAmountAfter = carryingAmountAfter,
            RecoveryCeiling = recoveryCeiling,
            ReserveImpact = 30m,
            SurplusDeficitImpact = 0m,
            Reason = "استرداد جزئي"
        };

    private async Task ApproveAsync(int operationId)
    {
        var operation = _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operationId);
        operation.Status = AssetOperationStatus.Approved;
        await _fixture.Data.Context.SaveChangesAsync(_ct);
    }
}
