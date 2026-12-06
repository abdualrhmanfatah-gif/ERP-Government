using System.Text.Json;
using ERP_Government.Application.Accounting.Commands.JournalEntries.CreateSystemJournalEntry;
using ERP_Government.Application.Accounting.Integration.Assets;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Accounting;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.Data.Interceptors;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets;

/// <summary>
/// T043 / T092: the produced-entry posting path writes the operation's effect through
/// the system entry command, links it once, and refuses a cancelled operation before
/// any financial write; completion happens only when the confirmation resolves.
/// </summary>
[TestFixture]
public class PostingPathTests
{
    private const int OperationId = 42;
    private const int PeriodId = 1;

    private static readonly DateOnly OperationDate = new(2026, 1, 15);

    private static readonly JsonSerializerOptions PayloadOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private ApplicationDbContext _context = null!;
    private ServiceProvider _provider = null!;
    private AssetOperationPostingRequestedHandler _handler = null!;
    private JournalEntryPostedHandler _completion = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            // The posting path writes entry, confirmation, and link in one
            // transaction; the in-memory store cannot roll one back, which is fine
            // because the guards run before anything is written (FR-014g).
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(new DispatchDomainEventsInterceptor())
            .Options;

        _context = new ApplicationDbContext(options);

        var sequence = new Mock<IDocumentSequenceService>();
        sequence
            .Setup(s => s.GenerateNextNumberAsync("JournalEntry", It.IsAny<CancellationToken>()))
            .ReturnsAsync("JE-000001");

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IApplicationDbContext>(_context);
        services.AddSingleton(sequence.Object);
        services.AddMediatR(configuration => configuration.RegisterServicesFromAssembly(
            typeof(CreateSystemJournalEntryCommand).Assembly));

        _provider = services.BuildServiceProvider();

        _handler = new AssetOperationPostingRequestedHandler(
            _context, _provider.GetRequiredService<ISender>());
        _completion = new JournalEntryPostedHandler(
            _context, new AssetOperationPostingMessage(_context));

        SeedLedger();
    }

    [TearDown]
    public void TearDown()
    {
        _provider?.Dispose();
        _context?.Dispose();
    }

    // ── FR-014g / FR-092: one transaction writes the entry and its link ────────

    [Test]
    public async Task Posting_writes_the_entry_its_confirmation_and_the_produced_link()
    {
        SeedOperation();

        await _handler.Handle(PostingRequest(), CancellationToken.None);

        var journal = _context.JournalEntries.AsNoTracking().Single();
        journal.SourceType.ShouldBe(AssetOperationLedgerSource.SourceType);
        journal.SourceId.ShouldBe(OperationId);
        journal.SourceAttempt.ShouldBe(1);
        journal.SourceOperation.ShouldBe(AssetOperationLedgerSource.Create);
        journal.EntryStatus.ShouldBe(EntryStatus.Posted);
        journal.IsSystemGenerated.ShouldBeTrue();

        var lines = _context.JournalEntryLines.AsNoTracking()
            .Where(line => line.JournalEntryId == journal.Id)
            .OrderBy(line => line.Sequence)
            .ToList();
        lines.Count.ShouldBe(2);
        lines.Sum(line => line.Debit).ShouldBe(1000m);
        lines.Sum(line => line.Credit).ShouldBe(1000m);

        // The confirmation is committed with the entry itself, never published first.
        var confirmation = _context.OutboxMessages.AsNoTracking()
            .Single(message => message.TypeName.Contains("JournalEntryPosted"));
        confirmation.AggregateId.ShouldBe(journal.Id.ToString());

        // FR-092: a produced link carries no allocation detail.
        var link = _context.AssetOperationJournalEntries.AsNoTracking().Single();
        link.AssetOperationId.ShouldBe(OperationId);
        link.JournalEntryId.ShouldBe(journal.Id);
        link.LinkPurpose.ShouldBe(AssetJournalLinkPurpose.ProducedEntry);
        link.JournalEntryType.ShouldBe(AssetJournalEntryType.Recognition);
        link.JournalEntryLineId.ShouldBeNull();
        link.AssetRegistrationLineId.ShouldBeNull();
        link.AllocationRole.ShouldBeNull();
        link.AllocatedBaseAmount.ShouldBeNull();

        // FR-014a: the operation stays Approved until its effect is confirmed.
        Operation().Status.ShouldBe(AssetOperationStatus.Approved);
    }

    [Test]
    public async Task A_redelivered_request_reuses_the_entry_rather_than_creating_a_second()
    {
        SeedOperation();

        await _handler.Handle(PostingRequest(), CancellationToken.None);
        await _handler.Handle(PostingRequest(), CancellationToken.None);

        _context.JournalEntries.AsNoTracking().Count().ShouldBe(1);
        _context.AssetOperationJournalEntries.AsNoTracking().Count().ShouldBe(1);
        Operation().Status.ShouldBe(AssetOperationStatus.Approved);
    }

    // ── T092 / FR-013d: the cancel-vs-posting race is settled before the write ─

    [Test]
    public async Task A_cancelled_operation_aborts_with_OperationCancelled_and_writes_no_entry()
    {
        SeedOperation(AssetOperationStatus.Cancelled);

        var exception = await Should.ThrowAsync<AssetOperationPostingException>(
            () => _handler.Handle(PostingRequest(), CancellationToken.None));

        exception.Code.ShouldBe(ErrorCodes.Assets.OperationCancelled);
        exception.Message.ShouldContain(ErrorCodes.Assets.OperationCancelled);
        exception.Message.ShouldMatch("[؀-ۿ]");

        _context.JournalEntries.AsNoTracking().ShouldBeEmpty();
        _context.AssetOperationJournalEntries.AsNoTracking().ShouldBeEmpty();
        _context.OutboxMessages.AsNoTracking().ShouldBeEmpty();
    }

    [Test]
    public async Task A_not_yet_approved_operation_is_refused_before_any_financial_write()
    {
        SeedOperation(AssetOperationStatus.Submitted);

        var exception = await Should.ThrowAsync<AssetOperationPostingException>(
            () => _handler.Handle(PostingRequest(), CancellationToken.None));

        exception.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        _context.JournalEntries.AsNoTracking().ShouldBeEmpty();
        _context.AssetOperationJournalEntries.AsNoTracking().ShouldBeEmpty();
    }

    // ── Guards that belong to the ledger, run before the entry is written ─────

    [Test]
    public async Task A_locked_period_aborts_before_the_entry_is_written()
    {
        SeedOperation();

        var period = _context.FiscalPeriods.Single();
        period.IsLockedForPosting = true;
        await _context.SaveChangesAsync(CancellationToken.None);

        var exception = await Should.ThrowAsync<AssetOperationPostingException>(
            () => _handler.Handle(PostingRequest(), CancellationToken.None));

        exception.Code.ShouldBe(ErrorCodes.Assets.PeriodLocked);
        _context.JournalEntries.AsNoTracking().ShouldBeEmpty();
    }

    [Test]
    public async Task A_request_without_entry_lines_is_refused_rather_than_posted_empty()
    {
        SeedOperation();

        var exception = await Should.ThrowAsync<AssetOperationPostingException>(
            () => _handler.Handle(PostingRequest(lines: []), CancellationToken.None));

        exception.Code.ShouldBe(ErrorCodes.Assets.OperationHasNoLines);
        _context.JournalEntries.AsNoTracking().ShouldBeEmpty();
    }

    [Test]
    public async Task A_request_whose_identity_contradicts_the_operation_is_refused()
    {
        SeedOperation();

        var exception = await Should.ThrowAsync<AssetOperationPostingException>(
            () => _handler.Handle(PostingRequest(attempt: 2), CancellationToken.None));

        exception.Code.ShouldBe(ErrorCodes.Request.InternalError);
        _context.JournalEntries.AsNoTracking().ShouldBeEmpty();
    }

    // ── FR-014a / FR-014h: completion waits for the confirmation ───────────────

    [Test]
    public async Task The_operation_completes_once_its_confirmation_resolves()
    {
        SeedOperation();
        await _handler.Handle(PostingRequest(), CancellationToken.None);

        await DispatchConfirmationAsync();

        Operation().Status.ShouldBe(AssetOperationStatus.Completed);
    }

    [Test]
    public async Task The_confirmation_resolves_even_when_the_link_row_is_not_persisted()
    {
        SeedOperation();
        await _handler.Handle(PostingRequest(), CancellationToken.None);

        _context.AssetOperationJournalEntries.RemoveRange(
            _context.AssetOperationJournalEntries);
        await _context.SaveChangesAsync(CancellationToken.None);

        await DispatchConfirmationAsync();

        Operation().Status.ShouldBe(AssetOperationStatus.Completed);
    }

    [Test]
    public async Task A_missing_confirmation_leaves_the_operation_Approved()
    {
        SeedOperation();
        await _handler.Handle(PostingRequest(), CancellationToken.None);

        _context.OutboxMessages.RemoveRange(_context.OutboxMessages);
        await _context.SaveChangesAsync(CancellationToken.None);

        await _completion.Handle(ConfirmationEvent(), CancellationToken.None);

        Operation().Status.ShouldBe(AssetOperationStatus.Approved);
    }

    [Test]
    public async Task A_cancelled_operation_never_reaches_Completed()
    {
        SeedOperation();
        await _handler.Handle(PostingRequest(), CancellationToken.None);

        var operation = _context.AssetOperations.Single();
        operation.Status = AssetOperationStatus.Cancelled;
        await _context.SaveChangesAsync(CancellationToken.None);

        await _completion.Handle(ConfirmationEvent(), CancellationToken.None);

        Operation().Status.ShouldBe(AssetOperationStatus.Cancelled);
    }

    [Test]
    public async Task An_already_completed_operation_is_left_alone_on_redelivery()
    {
        SeedOperation();
        await _handler.Handle(PostingRequest(), CancellationToken.None);
        await DispatchConfirmationAsync();

        await _completion.Handle(ConfirmationEvent(), CancellationToken.None);

        Operation().Status.ShouldBe(AssetOperationStatus.Completed);
    }

    // ── R15: the reversal pair cannot tear apart across saves ──────────────────

    [Test]
    public async Task The_reversal_completes_and_displaces_the_original_in_one_confirmation()
    {
        SeedOperation(AssetOperationStatus.Completed);
        SeedReversalOperation();

        await _handler.Handle(PostingRequest(
            sourceId: ReversalOperationId,
            sourceOperation: AssetOperationLedgerSource.Reverse), CancellationToken.None);

        var confirmation = _context.OutboxMessages.AsNoTracking()
            .Single(message => message.TypeName.Contains("JournalEntryPosted"))
            .Payload;
        var note = (JournalEntryPosted)JsonSerializer.Deserialize(
            confirmation, typeof(JournalEntryPosted), PayloadOptions)!;
        await _completion.Handle(note, CancellationToken.None);

        ReverseOperation().Status.ShouldBe(AssetOperationStatus.Completed);
        Operation().Status.ShouldBe(AssetOperationStatus.Reversed);
    }

    [Test]
    public async Task A_completed_reversal_redelivery_finishes_the_collision_torn_displacement()
    {
        // The crash the recovery covers: the reversal completed, but the original's
        // displacement save never committed — the old handler early-returned on the
        // redelivery and the original stayed Completed forever. Now the reversal's
        // own confirmation re-enters and heals the pair (R15).
        SeedOperation(AssetOperationStatus.Completed);
        SeedReversalOperation(AssetOperationStatus.Completed);

        await _completion.Handle(ConfirmationEvent(
            sourceId: ReversalOperationId,
            sourceOperation: AssetOperationLedgerSource.Reverse), CancellationToken.None);

        ReverseOperation().Status.ShouldBe(AssetOperationStatus.Completed);
        Operation().Status.ShouldBe(AssetOperationStatus.Reversed);
    }

    [Test]
    public async Task A_completed_non_reversal_redelivery_does_not_move_any_status()
    {
        SeedOperation(AssetOperationStatus.Completed);

        await _completion.Handle(ConfirmationEvent(), CancellationToken.None);

        Operation().Status.ShouldBe(AssetOperationStatus.Completed);
    }

    [Test]
    public async Task A_completed_reversal_whose_original_is_already_displaced_is_left_alone()
    {
        SeedReversalOperation(AssetOperationStatus.Completed);
        SeedOperation(AssetOperationStatus.Reversed);

        await _completion.Handle(ConfirmationEvent(
            sourceId: ReversalOperationId,
            sourceOperation: AssetOperationLedgerSource.Reverse), CancellationToken.None);

        ReverseOperation().Status.ShouldBe(AssetOperationStatus.Completed);
        Operation().Status.ShouldBe(AssetOperationStatus.Reversed,
            "الإزاحة المجردة لا تعيد قلب الأصل الأصلي");
    }

    [Test]
    public async Task A_terminally_failed_confirmation_never_completes_the_operation()
    {
        SeedOperation();
        await _handler.Handle(PostingRequest(), CancellationToken.None);

        // The confirmation exhausted its bounded retries and is Failed: a late
        // delivery of its notification must not read as a successful confirmation,
        // because the operation stays Approved while the effect is failing
        // (FR-014a, FR-014h).
        var message = _context.OutboxMessages.Single(m => m.TypeName.Contains("JournalEntryPosted"));
        message.Status = OutboxMessageStatus.Failed;
        await _context.SaveChangesAsync(CancellationToken.None);

        await _completion.Handle(ConfirmationEvent(), CancellationToken.None);
        await _completion.Handle(ConfirmationEvent(), CancellationToken.None);

        Operation().Status.ShouldBe(AssetOperationStatus.Approved);
    }

    // ── FR-003 / FR-083: recognition completion moves the cards ────────────────

    [Test]
    public async Task Completing_recognition_transitions_a_Draft_card_to_Active_with_the_line_readiness_date()
    {
        SeedOperation();
        var draft = SeedCard("AST-000001", AssetAssetStatus.Draft);
        var alreadyActive = SeedCard("AST-000002", AssetAssetStatus.Active);
        var inMaintenance = SeedCard("AST-000003", AssetAssetStatus.UnderMaintenance);
        _context.AssetRegistrationLines.Add(new AssetRegistrationLine
        {
            AssetOperationId = OperationId,
            LineNumber = 1,
            AssetId = draft.Id,
            AcquisitionType = AssetAcquisitionType.Purchase,
            CurrencyId = 1,
            BaseCurrencyId = 1,
            AvailableForUseDate = new DateOnly(2026, 1, 20)
        });
        await _context.SaveChangesAsync(CancellationToken.None);

        await _handler.Handle(PostingRequest(), CancellationToken.None);
        await DispatchConfirmationAsync();

        var draftCard = _context.Assets.AsNoTracking().Single(a => a.Code == "AST-000001");
        draftCard.Status.ShouldBe(AssetAssetStatus.Active);
        draftCard.AvailableForUseDate.ShouldBe(new DateOnly(2026, 1, 20));

        // Cards the count path already activated, or that sit in maintenance,
        // are left exactly as they are (only Draft/Registered/—cards move).
        _context.Assets.AsNoTracking().Single(a => a.Code == "AST-000002")
            .Status.ShouldBe(AssetAssetStatus.Active);
        _context.Assets.AsNoTracking().Single(a => a.Code == "AST-000003")
            .Status.ShouldBe(AssetAssetStatus.UnderMaintenance);
        alreadyActive.AvailableForUseDate.ShouldBe((DateOnly?)null);
    }

    [Test]
    public async Task A_Draft_card_without_a_line_readiness_date_activates_on_the_operation_date()
    {
        SeedOperation();
        var draft = SeedCard("AST-000010", AssetAssetStatus.Draft);
        _context.AssetRegistrationLines.Add(new AssetRegistrationLine
        {
            AssetOperationId = OperationId,
            LineNumber = 1,
            AssetId = draft.Id,
            AcquisitionType = AssetAcquisitionType.Purchase,
            CurrencyId = 1,
            BaseCurrencyId = 1
        });
        await _context.SaveChangesAsync(CancellationToken.None);

        await _handler.Handle(PostingRequest(), CancellationToken.None);
        await DispatchConfirmationAsync();

        var card = _context.Assets.AsNoTracking().Single(a => a.Code == "AST-000010");
        card.Status.ShouldBe(AssetAssetStatus.Active);
        card.AvailableForUseDate.ShouldBe(OperationDate);
    }

    [Test]
    public async Task Redelivering_the_confirmation_after_completion_does_not_retranslate_cards()
    {
        SeedOperation();
        var draft = SeedCard("AST-000011", AssetAssetStatus.Draft);
        _context.AssetRegistrationLines.Add(new AssetRegistrationLine
        {
            AssetOperationId = OperationId,
            LineNumber = 1,
            AssetId = draft.Id,
            AcquisitionType = AssetAcquisitionType.Purchase,
            CurrencyId = 1,
            BaseCurrencyId = 1,
            AvailableForUseDate = new DateOnly(2026, 1, 20)
        });
        await _context.SaveChangesAsync(CancellationToken.None);

        await _handler.Handle(PostingRequest(), CancellationToken.None);
        await DispatchConfirmationAsync();
        await _completion.Handle(ConfirmationEvent(), CancellationToken.None);

        var card = _context.Assets.AsNoTracking().Single(a => a.Code == "AST-000011");
        card.Status.ShouldBe(AssetAssetStatus.Active);
        card.AvailableForUseDate.ShouldBe(new DateOnly(2026, 1, 20));
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private Asset SeedCard(string code, AssetAssetStatus status)
    {
        var card = new Asset
        {
            Code = code,
            Name = code,
            Status = status,
            IsActive = true
        };
        _context.Assets.Add(card);
        return card;
    }

    private void SeedLedger()
    {
        _context.FiscalYears.Add(new FiscalYear
        {
            Id = 1,
            Name = "2026",
            YearNumber = 2026,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31),
            Status = FiscalYearStatus.Open
        });

        _context.FiscalPeriods.Add(new FiscalPeriod
        {
            Id = PeriodId,
            FiscalYearId = 1,
            PeriodNumber = 1,
            Name = "يناير",
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31)
        });

        _context.SaveChanges();
    }

    private void SeedOperation(AssetOperationStatus status = AssetOperationStatus.Approved)
    {
        _context.AssetOperations.Add(new AssetOperation
        {
            Id = OperationId,
            OperationNumber = "ASOP-000042",
            OperationType = AssetOperationType.Registration,
            OperationDate = OperationDate,
            Status = status,
            FiscalPeriodId = PeriodId
        });

        _context.SaveChanges();
    }

    private const int ReversalOperationId = 43;

    private void SeedReversalOperation(AssetOperationStatus status = AssetOperationStatus.Approved)
    {
        _context.AssetOperations.Add(new AssetOperation
        {
            Id = ReversalOperationId,
            OperationNumber = "ASOP-000043",
            OperationType = AssetOperationType.Registration,
            OperationDate = OperationDate,
            Status = status,
            FiscalPeriodId = PeriodId,
            ReversalOfOperationId = OperationId
        });

        _context.SaveChanges();
    }

    private AssetOperation ReverseOperation() =>
        _context.AssetOperations.AsNoTracking().Single(o => o.Id == ReversalOperationId);

    private AssetOperation Operation() =>
        _context.AssetOperations.AsNoTracking().Single(o => o.Id == OperationId);

    private static AssetOperationPostingRequested PostingRequest(
        IReadOnlyList<AssetOperationEntryLine>? lines = null,
        int attempt = 1,
        int? sourceId = null,
        string sourceOperation = AssetOperationLedgerSource.Create)
    {
        var operationId = sourceId ?? OperationId;
        return new AssetOperationPostingRequested
        {
            SourceEntityId = operationId,
            AssetOperationId = operationId,
            Effect = AssetJournalEntryType.Recognition,
            SourceAttempt = attempt,
            SourceOperation = sourceOperation,
            FiscalPeriodId = PeriodId,
            OperationDate = OperationDate,
            Lines = lines ?? new[]
            {
                new AssetOperationEntryLine { AccountId = 101, CurrencyId = 1, Debit = 1000m },
                new AssetOperationEntryLine { AccountId = 102, CurrencyId = 1, Credit = 1000m }
            }
        };
    }

    /// <summary>Dispatches the confirmation exactly as the outbox processor does.</summary>
    private async Task DispatchConfirmationAsync()
    {
        var payload = _context.OutboxMessages.AsNoTracking()
            .Single(message => message.TypeName.Contains("JournalEntryPosted"))
            .Payload;

        var confirmation = (JournalEntryPosted)JsonSerializer.Deserialize(
            payload, typeof(JournalEntryPosted), PayloadOptions)!;

        await _completion.Handle(confirmation, CancellationToken.None);
    }

    private JournalEntryPosted ConfirmationEvent(
        int? sourceId = null,
        string sourceOperation = AssetOperationLedgerSource.Create)
    {
        var journal = _context.JournalEntries.AsNoTracking().SingleOrDefault();
        var journalId = journal?.Id ?? 0;

        return new JournalEntryPosted
        {
            SourceEntityId = journalId,
            OccurredAt = DateTimeOffset.UtcNow,
            JournalEntryId = journalId,
            JournalId = journalId,
            SourceType = AssetOperationLedgerSource.SourceType,
            SourceId = sourceId ?? OperationId,
            SourceAttempt = 1,
            SourceOperation = sourceOperation
        };
    }
}
