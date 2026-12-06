using ERP_Government.Application.Assets.Disposals.Commands.CreateDisposal;
using ERP_Government.Application.Assets.Disposals.Commands.ExecuteDisposal;
using ERP_Government.Application.Assets.Disposals.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Disposals;

/// <summary>
/// FR-059 and FR-060a: <c>GainOrLoss = SaleProceedsBase − DisposalCostBase −
/// BookValueAtDisposal</c> holds for a draft row and for an executed one, and
/// the disposal cost leaves the result exactly once — the whole reason the
/// executor reads it into a single local and freezes the book value before it
/// subtracts anything.
/// </summary>
[TestFixture]
public class DisposalGainLossTests
{
    private static readonly DateOnly DisposalDate = new(2026, 1, 31);

    private ValuationOperationFixture _fx = null!;
    private CreateDisposalCommandHandler _create = null!;
    private ExecuteDisposalCommandHandler _execute = null!;
    private CancellationToken _ct;
    private int _baseCurrencyId;

    [SetUp]
    public void SetUp()
    {
        _fx = new ValuationOperationFixture();
        _ct = CancellationToken.None;
        _create = new CreateDisposalCommandHandler(_fx.Data.Context, _fx.Data.Sequence.Object);
        _execute = new ExecuteDisposalCommandHandler(_fx.Data.Context, _fx.Valuations, _fx.User);
        _baseCurrencyId = _fx.Data.Context.Currencies.Single().Id;
    }

    [TearDown]
    public void TearDown() => _fx.Dispose();

    [Test]
    public async Task The_result_subtracts_the_three_stored_terms_exactly_once()
    {
        var asset = _fx.Asset("AST-SALE");
        _fx.Register(asset.Id, 100m);
        _fx.Depreciate(asset.Id, 30m);

        var operationId = await CreateAsync(new DisposalLineInput(
            asset.Id, AssetDisposalMethod.Sale,
            SaleProceeds: 50m, SaleCurrencyId: _baseCurrencyId, ExchangeRateToBase: 1m,
            DisposalCostBase: 10m));

        // The draft row satisfies the identity too: its book value is a zero
        // placeholder, so the three terms are already in their final shape
        // (FR-059 — the constraint holds for a row in any state).
        var draft = _fx.Data.Table<AssetDisposalLine>().Single();
        draft.BookValueAtDisposal.ShouldBe(0m);
        draft.GainOrLoss.ShouldBe(
            draft.SaleProceedsBase - draft.DisposalCostBase - draft.BookValueAtDisposal);

        await ApproveAsync(operationId);
        var result = await _execute.Handle(new ExecuteDisposalCommand(operationId), _ct);
        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var line = _fx.Data.Table<AssetDisposalLine>().Single();
        line.GrossAmountAtDisposal.ShouldBe(100m);
        line.AccumulatedDepreciationAtDisposal.ShouldBe(30m);
        line.BookValueAtDisposal.ShouldBe(70m);
        line.SaleProceedsBase.ShouldBe(50m);
        line.DisposalCostBase.ShouldBe(10m);
        line.NetProceedsBase.ShouldBe(40m);

        // 50 − 10 − 70 = −30. Subtracting the cost twice would give −40.
        line.GainOrLoss.ShouldBe(-30m);
        line.GainOrLoss.ShouldBe(
            line.SaleProceedsBase - line.DisposalCostBase - line.BookValueAtDisposal);
        line.GainOrLoss.ShouldNotBe(-40m);
    }

    [Test]
    public async Task Each_line_of_a_mixed_document_deducts_its_own_cost_once()
    {
        var sale = _fx.Asset("AST-SALE-1");
        var writeOff = _fx.Asset("AST-WRITEOFF-1");

        // The asset sold is recognised on the disposal date itself: it has no
        // depreciation to accrue yet, and the accrual behind its snapshot is its
        // own recognition (FR-058).
        _fx.Register(sale.Id, 100m, operationDate: DisposalDate);
        _fx.Register(writeOff.Id, 100m);
        _fx.Depreciate(writeOff.Id, 40m);

        var operationId = await CreateAsync(
            new DisposalLineInput(sale.Id, AssetDisposalMethod.Sale,
                SaleProceeds: 50m, SaleCurrencyId: _baseCurrencyId, ExchangeRateToBase: 1m,
                DisposalCostBase: 10m),
            new DisposalLineInput(writeOff.Id, AssetDisposalMethod.WriteOff,
                DisposalCostBase: 25m));

        await ApproveAsync(operationId);
        var result = await _execute.Handle(new ExecuteDisposalCommand(operationId), _ct);
        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var lines = _fx.Data.Table<AssetDisposalLine>()
            .OrderBy(l => l.LineNumber).ToList();
        lines.Count.ShouldBe(2);

        // Sale: 50 − 10 − 100 = −60.
        lines[0].BookValueAtDisposal.ShouldBe(100m);
        lines[0].GainOrLoss.ShouldBe(-60m);

        // Write-off: 0 − 25 − 60 = −85.
        lines[1].SaleProceedsBase.ShouldBe(0m);
        lines[1].BookValueAtDisposal.ShouldBe(60m);
        lines[1].GainOrLoss.ShouldBe(-85m);

        foreach (var line in lines)
            line.GainOrLoss.ShouldBe(
                line.SaleProceedsBase - line.DisposalCostBase - line.BookValueAtDisposal);
    }

    [Test]
    public async Task A_stored_result_that_breaks_the_identity_is_refused()
    {
        var asset = _fx.Asset("AST-TAMPERED");
        _fx.Register(asset.Id, 100m);
        _fx.Depreciate(asset.Id, 30m);

        var operationId = await CreateAsync(new DisposalLineInput(
            asset.Id, AssetDisposalMethod.Sale,
            SaleProceeds: 50m, SaleCurrencyId: _baseCurrencyId, ExchangeRateToBase: 1m,
            DisposalCostBase: 10m));
        await ApproveAsync(operationId);

        var draft = _fx.Data.Table<AssetDisposalLine>().Single();
        draft.GainOrLoss = 999m;
        await _fx.Data.Context.SaveChangesAsync(_ct);

        var result = await _execute.Handle(new ExecuteDisposalCommand(operationId), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.DisposalCostDeductedTwice);

        var operation = _fx.Data.Context.AssetOperations.Single(o => o.Id == operationId);
        operation.ExecutedById.ShouldBeNull();
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.DomainEvents.ShouldBeEmpty();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<int> CreateAsync(params DisposalLineInput[] lines)
    {
        var created = await _create.Handle(
            new CreateDisposalCommand("قرار 1/2026", lines, OperationDate: DisposalDate),
            _ct);
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        return created.Value!.AssetOperationId;
    }

    private async Task ApproveAsync(int operationId)
    {
        var operation = _fx.Data.Context.AssetOperations.Single(o => o.Id == operationId);
        operation.Status = AssetOperationStatus.Approved;
        await _fx.Data.Context.SaveChangesAsync(_ct);
    }
}
