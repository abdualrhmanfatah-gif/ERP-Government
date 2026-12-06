using System.Text.Json;
using ERP_Government.Application.Accounting.Commands.JournalEntries.CreateSystemJournalEntry;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Events.Accounting;
using ERP_Government.Infrastructure.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Infrastructure.IntegrationTests.Accounting;

/// <summary>
/// T009 — <c>CreateSystemJournalEntryCommand</c> must persist the journal, its
/// lines, and the <c>JournalEntryPosted</c> confirmation atomically, with the
/// confirmation carrying the actual persisted journal id, and a retry must reuse
/// the committed journal instead of creating a second one (FR-014g, FR-014h,
/// SC-025).
/// </summary>
[TestFixture]
public sealed class SystemEntryAtomicityTests : IntegrationTestBase
{
    private const string SourceType = "AssetOperation";
    private const string SourceOperation = "Create";
    private const int SourceId = 4242;
    private const int SourceAttempt = 1;
    private const string OutboxTypeNameFragment = "JournalEntryPosted";

    private static readonly JsonSerializerOptions PayloadJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private AccountingSeed _seed = null!;

    [SetUp]
    public async Task SeedAccountingDataAsync() =>
        _seed = await TestDataSeeder.SeedAccountingAsync();

    [Test]
    public async Task Confirmation_PayloadCarriesPersistedNonZeroJournalId_AndCommitsTogetherWithJournalAndLines()
    {
        await using var context = TestDatabase.CreateContext();
        var handler = new CreateSystemJournalEntryCommandHandler(
            context, new DocumentSequenceService(context));

        var result = await handler.Handle(BuildCommand(), CancellationToken.None);

        result.Succeeded.ShouldBeTrue(string.Join("; ", result.Errors));
        var journalId = result.Value;
        journalId.ShouldBeGreaterThan(0);

        await using var verification = TestDatabase.CreateContext();

        // The journal and its lines are committed...
        var journal = await verification.JournalEntries.SingleAsync(e => e.Id == journalId);
        journal.SourceType.ShouldBe(SourceType);
        journal.SourceId.ShouldBe(SourceId);
        journal.SourceAttempt.ShouldBe(SourceAttempt);
        journal.SourceOperation.ShouldBe(SourceOperation);
        (await verification.JournalEntryLines.CountAsync(l => l.JournalEntryId == journalId))
            .ShouldBe(2);

        // ...and the confirmation was committed with them, in the same transaction.
        var message = await verification.OutboxMessages
            .SingleAsync(m => m.AggregateId == journalId.ToString());
        message.TypeName.ShouldContain(OutboxTypeNameFragment);

        var payload = JsonSerializer.Deserialize<JournalEntryPosted>(
            message.Payload, PayloadJsonOptions);
        payload.ShouldNotBeNull();
        payload.JournalEntryId.ShouldBe((long)journalId);
        payload.SourceEntityId.ShouldBe(journalId);
        payload.JournalId.ShouldBe(journalId);
        payload.SourceType.ShouldBe(SourceType);
        payload.SourceId.ShouldBe(SourceId);
        payload.SourceAttempt.ShouldBe(SourceAttempt);
        payload.SourceOperation.ShouldBe(SourceOperation);
    }

    [Test]
    public async Task Fault_BetweenEntrySaveAndLineSave_LeavesNoJournalNoLinesAndNoConfirmation()
    {
        var fault = new FaultInjector(FaultInjector.PendingJournalEntryLineInsert);
        await using var context = TestDatabase.CreateContext(fault);
        var handler = new CreateSystemJournalEntryCommandHandler(
            context, new DocumentSequenceService(context));

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => handler.Handle(BuildCommand(), CancellationToken.None));
        exception.Message.ShouldContain("Injected fault");

        await AssertNothingPersistedAsync();
    }

    [Test]
    public async Task Fault_DuringOutboxPersistence_LeavesNoJournalNoLinesAndNoConfirmation()
    {
        var fault = new FaultInjector(FaultInjector.PendingOutboxMessageInsert);
        await using var context = TestDatabase.CreateContext(fault);
        var handler = new CreateSystemJournalEntryCommandHandler(
            context, new DocumentSequenceService(context));

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => handler.Handle(BuildCommand(), CancellationToken.None));
        exception.Message.ShouldContain("Injected fault");

        await AssertNothingPersistedAsync();
    }

    [Test]
    public async Task Retry_WithSameSourceTuple_ReusesCommittedJournalAndConfirmation_WithoutDuplicateEffect()
    {
        int journalId;

        await using (var firstAttempt = TestDatabase.CreateContext())
        {
            var handler = new CreateSystemJournalEntryCommandHandler(
                firstAttempt, new DocumentSequenceService(firstAttempt));
            var first = await handler.Handle(BuildCommand(), CancellationToken.None);
            first.Succeeded.ShouldBeTrue(string.Join("; ", first.Errors));
            journalId = first.Value;
        }

        // The caller retries with the identical source tuple (duplicate delivery,
        // re-drive, or a process that crashed after commit but before the caller
        // observed the id).
        await using (var retry = TestDatabase.CreateContext())
        {
            var handler = new CreateSystemJournalEntryCommandHandler(
                retry, new DocumentSequenceService(retry));
            var second = await handler.Handle(BuildCommand(), CancellationToken.None);
            second.Succeeded.ShouldBeTrue(string.Join("; ", second.Errors));
            second.Value.ShouldBe(journalId);
        }

        await using var verification = TestDatabase.CreateContext();

        (await verification.JournalEntries.CountAsync(e =>
                e.SourceType == SourceType &&
                e.SourceId == SourceId &&
                e.SourceAttempt == SourceAttempt &&
                e.SourceOperation == SourceOperation))
            .ShouldBe(1);

        // No duplicate financial effect: still exactly two lines on the one entry.
        (await verification.JournalEntryLines.CountAsync(l => l.JournalEntryId == journalId))
            .ShouldBe(2);

        // The existing confirmation is reused, not recreated.
        (await verification.OutboxMessages.CountAsync(m =>
                m.TypeName != null && m.TypeName.Contains(OutboxTypeNameFragment)))
            .ShouldBe(1);
    }

    private CreateSystemJournalEntryCommand BuildCommand() => new()
    {
        SourceType = SourceType,
        SourceId = SourceId,
        SourceAttempt = SourceAttempt,
        SourceOperation = SourceOperation,
        DocumentDate = _seed.DocumentDate,
        PeriodId = _seed.PeriodId,
        FiscalYearId = _seed.FiscalYearId,
        Narration = "System entry atomicity test",
        Lines =
        [
            new SystemJournalEntryLine
            {
                AccountId = _seed.DebitAccountId,
                CurrencyId = _seed.CurrencyId,
                ExchangeRate = 1,
                Debit = 500,
                Credit = 0,
            },
            new SystemJournalEntryLine
            {
                AccountId = _seed.CreditAccountId,
                CurrencyId = _seed.CurrencyId,
                ExchangeRate = 1,
                Debit = 0,
                Credit = 500,
            },
        ],
    };

    private static async Task AssertNothingPersistedAsync()
    {
        await using var verification = TestDatabase.CreateContext();
        (await verification.JournalEntries.CountAsync()).ShouldBe(0);
        (await verification.JournalEntryLines.CountAsync()).ShouldBe(0);
        (await verification.OutboxMessages.CountAsync()).ShouldBe(0);
    }
}
