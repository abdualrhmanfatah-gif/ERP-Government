using ERP_Government.Application.Assets.Disposals.Commands.CreateDisposal;
using ERP_Government.Application.Assets.Disposals.Commands.ExecuteDisposal;
using ERP_Government.Application.Assets.Disposals.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Disposals;

/// <summary>
/// FR-060, FR-060b and FR-103: proceeds that do not exist are stored as an
/// explicit zero rather than as an empty cell, while <c>NetProceedsBase</c> and
/// <c>GainOrLoss</c> are the only two money columns a document may take below
/// zero. Everything else is a quantity and stays non-negative.
/// </summary>
[TestFixture]
public class NetProceedsSignTests
{
    private static readonly DateOnly RecognitionDate = new(2026, 1, 1);

    private ValuationOperationFixture _fx = null!;
    private CreateDisposalCommandHandler _create = null!;
    private ExecuteDisposalCommandHandler _execute = null!;
    private CancellationToken _ct;

    [SetUp]
    public void SetUp()
    {
        _fx = new ValuationOperationFixture();
        _ct = CancellationToken.None;
        _create = new CreateDisposalCommandHandler(_fx.Data.Context, _fx.Data.Sequence.Object);
        _execute = new ExecuteDisposalCommandHandler(_fx.Data.Context, _fx.Valuations, _fx.User);
    }

    [TearDown]
    public void TearDown() => _fx.Dispose();

    [Test]
    public async Task A_write_off_stores_zero_proceeds_and_a_negative_net()
    {
        var asset = _fx.Asset("AST-WRITEOFF");
        _fx.Register(asset.Id, 100m);

        // Disposed on the recognition date: for an asset not yet depreciated,
        // the accrual behind the snapshot is its own recognition (FR-058).
        var operationId = await CreateAsync(
            [new DisposalLineInput(asset.Id, AssetDisposalMethod.WriteOff,
                DisposalCostBase: 25m)],
            RecognitionDate);

        // The sign is already part of the stored row, before execution.
        var draft = _fx.Data.Table<AssetDisposalLine>().Single();
        draft.SaleProceeds.ShouldBeNull();
        draft.SaleProceedsBase.ShouldBe(0m);
        draft.DisposalCostBase.ShouldBe(25m);
        draft.NetProceedsBase.ShouldBe(-25m);
        draft.GainOrLoss.ShouldBe(-25m);

        var operation = _fx.Data.Context.AssetOperations.Single(o => o.Id == operationId);
        operation.Status = AssetOperationStatus.Approved;
        await _fx.Data.Context.SaveChangesAsync(_ct);

        var result = await _execute.Handle(new ExecuteDisposalCommand(operationId), _ct);
        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var line = _fx.Data.Table<AssetDisposalLine>().Single();
        line.SaleProceedsBase.ShouldBe(0m);
        line.DisposalCostBase.ShouldBe(25m);
        line.BookValueAtDisposal.ShouldBe(100m);
        line.NetProceedsBase.ShouldBe(-25m);
        line.GainOrLoss.ShouldBe(-125m);

        // FR-103: only the two derived columns carry a sign.
        line.GrossAmountAtDisposal.ShouldBeGreaterThanOrEqualTo(0m);
        line.AccumulatedDepreciationAtDisposal.ShouldBeGreaterThanOrEqualTo(0m);
        line.AccumulatedImpairmentAtDisposal.ShouldBeGreaterThanOrEqualTo(0m);
        line.BookValueAtDisposal.ShouldBeGreaterThanOrEqualTo(0m);
        line.SaleProceedsBase.ShouldBeGreaterThanOrEqualTo(0m);
        line.DisposalCostBase.ShouldBeGreaterThanOrEqualTo(0m);
        line.NetProceedsBase.ShouldBeLessThan(0m);
        line.GainOrLoss.ShouldBeLessThan(0m);
    }

    [Test]
    public async Task A_negative_sale_proceeds_input_is_refused()
    {
        var asset = _fx.Asset("AST-NEGATIVE");
        var baseCurrencyId = _fx.Data.Context.Currencies.Single().Id;

        var created = await _create.Handle(
            new CreateDisposalCommand(
                "قرار 2/2026",
                [new DisposalLineInput(asset.Id, AssetDisposalMethod.Sale,
                    SaleProceeds: -5m, SaleCurrencyId: baseCurrencyId, ExchangeRateToBase: 1m)],
                OperationDate: RecognitionDate),
            _ct);

        created.Succeeded.ShouldBeFalse();
        created.Code.ShouldBe(ErrorCodes.Request.ValidationFailed);
        _fx.Data.Table<AssetDisposal>().ShouldBeEmpty();
        _fx.Data.Table<AssetDisposalLine>().ShouldBeEmpty();
    }

    [Test]
    public async Task A_negative_disposal_cost_input_is_refused()
    {
        var asset = _fx.Asset("AST-NEGATIVE-COST");

        var created = await _create.Handle(
            new CreateDisposalCommand(
                "قرار 3/2026",
                [new DisposalLineInput(asset.Id, AssetDisposalMethod.WriteOff,
                    DisposalCostBase: -1m)],
                OperationDate: RecognitionDate),
            _ct);

        created.Succeeded.ShouldBeFalse();
        created.Code.ShouldBe(ErrorCodes.Request.ValidationFailed);
        _fx.Data.Table<AssetDisposal>().ShouldBeEmpty();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<int> CreateAsync(
        IReadOnlyList<DisposalLineInput> lines, DateOnly operationDate)
    {
        var created = await _create.Handle(
            new CreateDisposalCommand("قرار 1/2026", lines, OperationDate: operationDate),
            _ct);
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        return created.Value!.AssetOperationId;
    }
}
