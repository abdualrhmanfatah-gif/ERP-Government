using ERP_Government.Application.Assets.Depreciation.Commands.PostDepreciation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Domain.FinancialSettings.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Depreciation;

/// <summary>
/// FR-077 and the <c>PostDepreciation</c> contract (contracts/use-cases.md §9):
/// the run posts only from <c>Approved</c>, only once every batch has landed, and
/// only as a balanced system entry built from the group's accounts — the status
/// itself waits for the ledger confirmation (FR-014a).
/// </summary>
[TestFixture]
public class DepreciationPostTests
{
    private static readonly DateOnly JanuaryFrom = new(2026, 1, 1);
    private static readonly DateOnly JanuaryTo = new(2026, 1, 31);

    private DepreciationFixture _fixture = null!;
    private PostDepreciationCommandHandler _handler = null!;
    private int _expenseAccountId;
    private int _accumulatedAccountId;
    private CancellationToken _ct;

    [SetUp]
    public void SetUp()
    {
        _fixture = new DepreciationFixture();
        _ct = CancellationToken.None;

        var context = _fixture.Data.Context;
        var expense = new Account { Code = "5100", Name = "مصروف الإهلاك" };
        var accumulated = new Account { Code = "1610", Name = "مجمع الإهلاك" };
        context.Accounts.AddRange(expense, accumulated);
        context.SaveChanges();

        _expenseAccountId = expense.Id;
        _accumulatedAccountId = accumulated.Id;
        _fixture.Data.Group.DepreciationExpenseAccountId = expense.Id;
        _fixture.Data.Group.AccumulatedDepreciationAccountId = accumulated.Id;
        context.SaveChanges();

        _handler = new PostDepreciationCommandHandler(context, _fixture.Valuations);
    }

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task Posting_raises_one_balanced_request_and_leaves_the_run_approved()
    {
        SeedBaseCurrency();
        var asset = RegisteredAsset("AST-OK");
        var operation = RunOperation(AssetOperationStatus.Approved);
        _fixture.Data.Seed(Header(operation));
        _fixture.Data.Seed(Line(operation, asset));

        var result = await _handler.Handle(
            new PostDepreciationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeTrue(string.Join(", ", result.Errors));

        var posted = _fixture.Data.Context.AssetOperations.Single(o => o.Id == operation.Id);
        posted.Status.ShouldBe(AssetOperationStatus.Approved);

        var request = posted.DomainEvents.OfType<AssetOperationPostingRequested>().ShouldHaveSingleItem();
        request.Effect.ShouldBe(AssetJournalEntryType.Depreciation);
        request.Lines.Count.ShouldBe(2);
        request.Lines.Sum(l => l.Debit).ShouldBe(15m);
        request.Lines.Sum(l => l.Credit).ShouldBe(15m);
        request.Lines.ShouldContain(l => l.Debit == 15m && l.AccountId == _expenseAccountId);
        request.Lines.ShouldContain(l => l.Credit == 15m && l.AccountId == _accumulatedAccountId);
        request.Narration.ShouldNotBeNullOrWhiteSpace();
    }

    [Test]
    public async Task Posting_without_an_approved_run_is_refused()
    {
        SeedBaseCurrency();
        var asset = RegisteredAsset("AST-OK");
        var operation = RunOperation(AssetOperationStatus.Draft);
        _fixture.Data.Seed(Header(operation));
        _fixture.Data.Seed(Line(operation, asset));

        var result = await _handler.Handle(
            new PostDepreciationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        _fixture.Data.Context.AssetOperations
            .Single(o => o.Id == operation.Id).DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public async Task Posting_before_every_batch_has_landed_is_refused()
    {
        SeedBaseCurrency();
        var eligible = RegisteredAsset("AST-OK");
        var notReady = _fixture.Asset("AST-NOT-READY", availableForUseDate: null);
        var operation = RunOperation(AssetOperationStatus.Approved);
        _fixture.Data.Seed(Header(operation));

        // A line exists — but for the wrong asset: the eligible one still waits.
        _fixture.Data.Seed(Line(operation, notReady));

        var result = await _handler.Handle(
            new PostDepreciationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        _ = eligible;
    }

    [Test]
    public async Task Posting_a_completed_run_is_refused_as_already_posted()
    {
        SeedBaseCurrency();
        var asset = RegisteredAsset("AST-OK");
        var operation = RunOperation(AssetOperationStatus.Completed);
        _fixture.Data.Seed(Header(operation));
        _fixture.Data.Seed(Line(operation, asset));

        var result = await _handler.Handle(
            new PostDepreciationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.DepreciationAlreadyPosted);
    }

    [Test]
    public async Task Posting_without_a_single_line_is_refused()
    {
        SeedBaseCurrency();
        RegisteredAsset("AST-OK");
        var operation = RunOperation(AssetOperationStatus.Approved);
        _fixture.Data.Seed(Header(operation));

        var result = await _handler.Handle(
            new PostDepreciationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationHasNoLines);
    }

    [Test]
    public async Task Posting_without_a_configured_group_account_is_refused()
    {
        SeedBaseCurrency();
        var asset = RegisteredAsset("AST-OK");
        _fixture.Data.Group.DepreciationExpenseAccountId = null;
        await _fixture.Data.Context.SaveChangesAsync(_ct);

        var operation = RunOperation(AssetOperationStatus.Approved);
        _fixture.Data.Seed(Header(operation));
        _fixture.Data.Seed(Line(operation, asset));

        var result = await _handler.Handle(
            new PostDepreciationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Accounting.AccountNotFound);
    }

    [Test]
    public async Task Posting_without_a_base_currency_is_refused()
    {
        var asset = RegisteredAsset("AST-OK");
        var operation = RunOperation(AssetOperationStatus.Approved);
        _fixture.Data.Seed(Header(operation));
        _fixture.Data.Seed(Line(operation, asset));

        var result = await _handler.Handle(
            new PostDepreciationCommand(operation.Id), _ct);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.FinancialSettings.CurrencyNotFound);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void SeedBaseCurrency()
    {
        _fixture.Data.Context.Currencies.Add(new Currency
        {
            Code = "SAR",
            Name = "ريال سعودي",
            Symbol = "ر.س",
            IsBase = true
        });
        _fixture.Data.Context.SaveChanges();
    }

    private Asset RegisteredAsset(string code)
    {
        var asset = _fixture.Asset(code);
        _fixture.Register(asset.Id, 1000m);
        return asset;
    }

    private AssetOperation RunOperation(AssetOperationStatus status) =>
        _fixture.Data.Operation(
            type: AssetOperationType.Depreciation,
            status: status);

    private static AssetDepreciationRun Header(AssetOperation operation) =>
        new()
        {
            AssetOperationId = operation.Id,
            PeriodFrom = JanuaryFrom,
            PeriodTo = JanuaryTo
        };

    private static AssetDepreciationLine Line(AssetOperation operation, Asset asset) =>
        new()
        {
            AssetOperationId = operation.Id,
            LineNumber = 1,
            AssetId = asset.Id,
            Method = AssetDepreciationMethod.StraightLine,
            CalculationFrom = JanuaryFrom,
            CalculationTo = JanuaryTo,
            CarryingAmountBefore = 1000m,
            AccumulatedDepreciationBefore = 0m,
            ResidualValue = 100m,
            RemainingLifeMonths = 60m,
            ProrationConvention = AssetProrationConvention.Monthly,
            Amount = 15m
        };
}
