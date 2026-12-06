using ERP_Government.Application.Assets.Disposals.Commands.CreateDisposal;
using ERP_Government.Application.Assets.Disposals.Commands.ExecuteDisposal;
using ERP_Government.Application.Assets.Disposals.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Disposals;

/// <summary>
/// FR-060: a foreign-currency sale is converted with the rate fixed on the
/// document — <c>SaleProceeds × ExchangeRateToBase</c>, rounded once — and a
/// proceeds figure that arrives without its currency or without its rate is
/// refused both at the draft and at execution.
/// </summary>
[TestFixture]
public class DisposalCurrencyTests
{
    private static readonly DateOnly DisposalDate = new(2026, 1, 31);

    private ValuationOperationFixture _fx = null!;
    private CreateDisposalCommandHandler _create = null!;
    private ExecuteDisposalCommandHandler _execute = null!;
    private CancellationToken _ct;
    private int _baseCurrencyId;
    private int _foreignCurrencyId;

    [SetUp]
    public void SetUp()
    {
        _fx = new ValuationOperationFixture();
        _ct = CancellationToken.None;
        _create = new CreateDisposalCommandHandler(_fx.Data.Context, _fx.Data.Sequence.Object);
        _execute = new ExecuteDisposalCommandHandler(_fx.Data.Context, _fx.Valuations, _fx.User);
        _baseCurrencyId = _fx.Data.Context.Currencies.Single().Id;

        var foreign = new Currency
        {
            Code = "USD",
            Name = "دولار أمريكي",
            IsBase = false,
            IsActive = true
        };
        _fx.Data.Context.Currencies.Add(foreign);
        _fx.Data.Context.SaveChanges();
        _foreignCurrencyId = foreign.Id;
    }

    [TearDown]
    public void TearDown() => _fx.Dispose();

    [Test]
    public async Task A_foreign_currency_sale_converts_with_the_document_rate()
    {
        var asset = _fx.Asset("AST-FX");
        _fx.Register(asset.Id, 100m);
        _fx.Depreciate(asset.Id, 30m);

        var operationId = await CreateAsync(new DisposalLineInput(
            asset.Id, AssetDisposalMethod.Sale,
            SaleProceeds: 100m, SaleCurrencyId: _foreignCurrencyId, ExchangeRateToBase: 37.5m,
            DisposalCostBase: 0m));
        await ApproveAsync(operationId);

        var draft = _fx.Data.Table<AssetDisposalLine>().Single();
        draft.SaleCurrencyId.ShouldBe(_foreignCurrencyId);
        draft.SaleProceedsBase.ShouldBe(3750m);

        var result = await _execute.Handle(new ExecuteDisposalCommand(operationId), _ct);
        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");

        var line = _fx.Data.Table<AssetDisposalLine>().Single();
        line.SaleProceeds.ShouldBe(100m);
        line.ExchangeRateToBase.ShouldBe(37.5m);
        line.SaleProceedsBase.ShouldBe(3750m);
        line.BookValueAtDisposal.ShouldBe(70m);
        line.GainOrLoss.ShouldBe(3750m - 0m - 70m);
    }

    [Test]
    public async Task Proceeds_without_a_currency_are_refused_at_the_draft()
    {
        var asset = _fx.Asset("AST-FX-NOCUR");

        var created = await _create.Handle(
            new CreateDisposalCommand(
                "قرار 1/2026",
                [new DisposalLineInput(asset.Id, AssetDisposalMethod.Sale, SaleProceeds: 50m)],
                OperationDate: DisposalDate),
            _ct);

        created.Succeeded.ShouldBeFalse();
        created.Code.ShouldBe(ErrorCodes.Assets.DisposalSaleCurrencyRequired);
        _fx.Data.Table<AssetDisposal>().ShouldBeEmpty();
    }

    [Test]
    public async Task Proceeds_without_a_rate_are_refused_at_the_draft()
    {
        var asset = _fx.Asset("AST-FX-NORATE");

        var created = await _create.Handle(
            new CreateDisposalCommand(
                "قرار 2/2026",
                [new DisposalLineInput(asset.Id, AssetDisposalMethod.Sale,
                    SaleProceeds: 50m, SaleCurrencyId: _foreignCurrencyId)],
                OperationDate: DisposalDate),
            _ct);

        created.Succeeded.ShouldBeFalse();
        created.Code.ShouldBe(ErrorCodes.Assets.DisposalExchangeRateRequired);
    }

    [Test]
    public async Task A_stored_row_that_lost_its_rate_is_refused_at_execution()
    {
        var asset = _fx.Asset("AST-FX-TAMPER");
        _fx.Register(asset.Id, 100m);
        _fx.Depreciate(asset.Id, 30m);

        var operationId = await CreateAsync(new DisposalLineInput(
            asset.Id, AssetDisposalMethod.Sale,
            SaleProceeds: 50m, SaleCurrencyId: _foreignCurrencyId, ExchangeRateToBase: 2m,
            DisposalCostBase: 0m));
        await ApproveAsync(operationId);

        var draft = _fx.Data.Table<AssetDisposalLine>().Single();
        draft.ExchangeRateToBase = null;
        await _fx.Data.Context.SaveChangesAsync(_ct);

        var result = await _execute.Handle(new ExecuteDisposalCommand(operationId), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.DisposalExchangeRateRequired);
        _fx.Data.Context.AssetOperations.Single(o => o.Id == operationId)
            .ExecutedById.ShouldBeNull();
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
