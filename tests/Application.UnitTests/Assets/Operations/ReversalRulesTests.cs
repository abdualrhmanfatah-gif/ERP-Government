using ERP_Government.Application.Assets.Operations.Commands.ReverseOperation;
using ERP_Government.Application.Accounting.Integration.Assets;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Domain.FinancialSettings.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-022a: one reversal per original, no reversing a reversal, and a later live
/// operation on the same asset blocks — the reversal is complete, non-repeatable, and
/// never silently contradicts newer work.
/// </summary>
[TestFixture]
public class ReversalRulesTests
{
    private const int UserId = 7;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    private async Task<Result<int>> ReverseAsync(
        AssetOperation operation, string reason = "تصحيح بعد اكتشاف خطأ") =>
        await new ReverseOperationCommandHandler(
                _data.Context, _data.Identity.Object,
                AssetOperationTestData.User(UserId), _data.Sequence.Object)
            .Handle(new ReverseOperationCommand(
                    operation.Id, operation.RowVersion,
                    AssetOperationTestData.ReversalDate, reason),
                CancellationToken.None);

    private Currency SeedCurrency()
    {
        var currency = new Currency
        {
            Code = "SAR",
            Name = "ريال سعودي",
            Symbol = "ر.س"
        };
        _data.Seed(currency);
        return currency;
    }

    private JournalEntryLine SeedLine(JournalEntry journal, Currency currency, decimal debit, decimal credit)
    {
        var line = new JournalEntryLine
        {
            JournalEntryId = journal.Id,
            Sequence = 1,
            AccountId = _data.Account.Id,
            CurrencyId = currency.Id,
            ExchangeRate = 1m,
            Debit = debit,
            Credit = credit,
            Description = "قيد الأصل"
        };
        _data.Seed(line);
        return line;
    }

    [Test]
    public async Task Reverse_ACompletedOperation_CreatesExactlyOneReversalLinkedToIt()
    {
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeTrue();

        var reversal = _data.Table<AssetOperation>()
            .Single(o => o.ReversalOfOperationId == original.Id);
        reversal.Id.ShouldNotBe(original.Id);
        reversal.OperationNumber.ShouldNotBe(original.OperationNumber);
        reversal.OperationType.ShouldBe(original.OperationType);

        // R13: the reversal is dated on its own effective date — the original's date
        // and period binding are not copied, and the reversal lands in the open period
        // that covers the correction.
        reversal.OperationDate.ShouldBe(AssetOperationTestData.ReversalDate);
        reversal.FiscalPeriodId.ShouldBe(_data.FiscalPeriod.Id);
        original.OperationDate.ShouldBe(new DateOnly(2026, 3, 1));
        reversal.Reason.ShouldBe("تصحيح بعد اكتشاف خطأ");

        // A receipt has no ledger effect, so the pair settles at once: the reversal
        // completes and the original is displaced in the same save (research D21).
        reversal.Status.ShouldBe(AssetOperationStatus.Completed);
        original.Status.ShouldBe(AssetOperationStatus.Reversed);

        // Row-level permission: the per-type Reverse code, not a generic one (FR-111).
        _data.AuthorizationRequests.ShouldContain(
            (UserId, PermissionCodes.AssetReceiptsReverse));
    }

    [Test]
    public async Task Reverse_TheSameOriginalTwice_IsRefusedWithOneReversalLeftBehind()
    {
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        (await ReverseAsync(original)).Succeeded.ShouldBeTrue();

        var reloaded = _data.Table<AssetOperation>().Single(o => o.Id == original.Id);
        var second = await ReverseAsync(reloaded);

        second.Succeeded.ShouldBeFalse();
        second.Code.ShouldBe(ErrorCodes.Assets.OperationAlreadyReversed);
        _data.Table<AssetOperation>()
            .Count(o => o.ReversalOfOperationId == original.Id)
            .ShouldBe(1);
    }

    [Test]
    public async Task Reverse_AReversal_IsRefused()
    {
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        (await ReverseAsync(original)).Succeeded.ShouldBeTrue();
        var reversal = _data.Table<AssetOperation>()
            .Single(o => o.ReversalOfOperationId == original.Id);

        var result = await ReverseAsync(reversal);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CannotReverseReversal);
        _data.Table<AssetOperation>()
            .Count(o => o.ReversalOfOperationId == reversal.Id)
            .ShouldBe(0);
    }

    [Test]
    public async Task Reverse_IsRefusedWhenALaterOperationTouchesTheSameAsset()
    {
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        _data.LineFor(original, _data.Asset);

        var later = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        later.OperationDate = original.OperationDate.AddDays(15);
        _data.Context.SaveChanges();
        _data.LineFor(later, _data.Asset);

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.ReversalNotAllowed);
        _data.Table<AssetOperation>()
            .Count(o => o.ReversalOfOperationId != null)
            .ShouldBe(0);
    }

    [Test]
    public async Task Reverse_AFinancialOperation_AsksForANegatingEntryUnderTheReverseSourceTuple()
    {
        var original = _data.Operation(
            type: AssetOperationType.Registration, status: AssetOperationStatus.Completed);
        var currency = SeedCurrency();
        var journal = _data.LedgerEntry(original, AssetJournalEntryType.Recognition);
        var sourceLine = SeedLine(journal, currency, debit: 1000m, credit: 0m);
        _data.Link(original, journal, AssetJournalEntryType.Recognition);

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeTrue();

        var reversal = _data.Table<AssetOperation>()
            .Single(o => o.ReversalOfOperationId == original.Id);

        // FR-014a: the financial pair is not settled by creation — the reversal waits
        // for its entry's confirmation, and the original stands until then.
        reversal.Status.ShouldBe(AssetOperationStatus.Approved);
        original.Status.ShouldBe(AssetOperationStatus.Completed);

        var request = reversal.DomainEvents
            .OfType<AssetOperationPostingRequested>()
            .ShouldHaveSingleItem();
        request.SourceOperation.ShouldBe(AssetOperationLedgerSource.Reverse);
        request.SourceAttempt.ShouldBe(AssetOperationLedgerSource.AttemptFor(AssetJournalEntryType.Recognition));
        request.Effect.ShouldBe(AssetJournalEntryType.Recognition);

        var reversing = request.Lines.ShouldHaveSingleItem();
        reversing.AccountId.ShouldBe(sourceLine.AccountId);
        reversing.CurrencyId.ShouldBe(sourceLine.CurrencyId);
        reversing.ExchangeRate.ShouldBe(sourceLine.ExchangeRate);
        reversing.Debit.ShouldBe(0m);
        reversing.Credit.ShouldBe(1000m);
        reversing.Description!.ShouldContain("عكس");
    }

    [Test]
    public async Task Reverse_ASharedEntry_OnlyNegatesThisOperationsShare()
    {
        var original = _data.Operation(
            type: AssetOperationType.Registration, status: AssetOperationStatus.Completed);
        var other = _data.Operation(
            type: AssetOperationType.Registration, status: AssetOperationStatus.Completed);
        var currency = SeedCurrency();
        var journal = _data.LedgerEntry(original, AssetJournalEntryType.Recognition);
        var sourceLine = SeedLine(journal, currency, debit: 1000m, credit: 0m);
        _data.Link(original, journal, AssetJournalEntryType.Recognition);

        // FR-097: another operation holds 300 of this entry, so the entry is shared and
        // must never be reversed whole through this operation.
        _data.Seed(new AssetOperationJournalEntry
        {
            AssetOperationId = other.Id,
            JournalEntryId = journal.Id,
            LinkPurpose = AssetJournalLinkPurpose.Allocation,
            JournalEntryType = AssetJournalEntryType.Recognition,
            JournalEntryLineId = sourceLine.Id,
            AllocatedBaseAmount = 300m,
            AllocationRole = AssetAllocationRole.AssetGross
        });

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeTrue();

        var reversal = _data.Table<AssetOperation>()
            .Single(o => o.ReversalOfOperationId == original.Id);
        var request = reversal.DomainEvents
            .OfType<AssetOperationPostingRequested>()
            .ShouldHaveSingleItem();
        var reversing = request.Lines.ShouldHaveSingleItem();
        reversing.Credit.ShouldBe(700m);
        reversing.Debit.ShouldBe(0m);
    }

    [Test]
    public void Reverse_WithoutAReason_IsRejectedByTheValidator()
    {
        var outcome = new ReverseOperationCommandValidator()
            .Validate(new ReverseOperationCommand(
                1, [1], AssetOperationTestData.ReversalDate, Reason: "   "));

        outcome.IsValid.ShouldBeFalse();
        outcome.Errors.ShouldContain(e => e.ErrorMessage.Contains("سبب العكس"));
    }
}
