using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Operations.Queries.GetOperationById;
using ERP_Government.Application.Assets.Operations.Queries.GetProcessingStatus;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-014i, FR-014b, FR-014d: the derived processing indicator never carries the raw
/// exception text stored on the outbox message, and every failure it reports carries a
/// stable error code, a safe Arabic message, and a trace id equal to the outbox message
/// id. A failed confirmation stays visible even when the request already succeeded.
/// </summary>
[TestFixture]
public class ProcessingIndicatorTests
{
    private const int OperationId = 42;
    private const int JournalId = 7;

    private const string RawSqlText =
        "Invalid column name 'LeaseExpiry' in table 'dbo.OutboxMessages' (SqlException 207, severity 16, state 1)";

    private const string RawTimeoutText =
        "Execution Timeout Expired after 30001 ms while reading from table 'dbo.JournalEntries'";

    private const string RawConnectionStringText =
        "A network-related or instance-specific error occurred while establishing a connection to SQL Server at erp-db.internal:1433";

    private const string RequestTypeName =
        "ERP_Government.Domain.Events.Assets.AssetOperationPostingRequested, ERP-Government.Domain";

    private const string ConfirmationTypeName =
        "ERP_Government.Domain.Events.Accounting.JournalEntryPosted, ERP-Government.Domain";

    private Mock<IApplicationDbContext> _context = null!;
    private AssetOperationPostingMessage _posting = null!;

    [SetUp]
    public void SetUp()
    {
        _context = new Mock<IApplicationDbContext>();
        _posting = new AssetOperationPostingMessage(_context.Object);

        _context.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        SetOutbox();
        SetJournals();
        SetOperations();
    }

    // ── FR-014i: safe failure presentation ────────────────────────────────────

    [Test]
    public async Task Failed_request_stage_reports_code_arabic_message_and_trace_id()
    {
        SetOutbox(RequestMessage(101, OutboxMessageStatus.Failed, RawSqlText));

        var status = await DeriveAsync();

        var request = status.Stages.Single(s => s.Stage == AssetProcessingStage.PostingRequest);
        request.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        request.ErrorCode.ShouldNotBeNullOrEmpty();
        request.Message.ShouldNotBeNullOrEmpty();
        request.Message.ShouldNotContain(RawSqlText);
        request.Message.ShouldMatch("[\u0600-\u06FF]");
        request.TraceId.ShouldBe("101");
        request.LastAttemptAt.ShouldNotBeNull();
        status.State.ShouldBe(AssetProcessingState.NeedsIntervention);
    }

    [Test]
    public async Task Failed_confirmation_wins_over_processed_request()
    {
        SetOutbox(
            RequestMessage(101, OutboxMessageStatus.Processed),
            ConfirmationMessage(102, JournalId, OutboxMessageStatus.Failed, RawTimeoutText));
        SetJournals(LedgerEntry(JournalId));

        var status = await DeriveAsync();

        var request = status.Stages.Single(s => s.Stage == AssetProcessingStage.PostingRequest);
        request.State.ShouldBe(AssetProcessingState.Complete);

        var confirmation = status.Stages.Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        confirmation.Effect.ShouldBe(AssetProcessingEffect.Recognition);
        confirmation.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        confirmation.ErrorCode.ShouldNotBeNullOrEmpty();
        confirmation.Message.ShouldNotBeNullOrEmpty();
        confirmation.Message.ShouldNotContain(RawTimeoutText);
        confirmation.Message.ShouldMatch("[\u0600-\u06FF]");
        confirmation.TraceId.ShouldBe("102");
        confirmation.LastAttemptAt.ShouldNotBeNull();

        status.State.ShouldBe(AssetProcessingState.NeedsIntervention);
    }

    [Test]
    public async Task Sweep_of_outbox_states_never_leaks_raw_exception_text()
    {
        var scenarios = new[]
        {
            new[] { RequestMessage(101, OutboxMessageStatus.Failed, RawSqlText) },
            new[]
            {
                RequestMessage(101, OutboxMessageStatus.Processed),
                ConfirmationMessage(102, JournalId, OutboxMessageStatus.Failed, RawTimeoutText)
            },
            // A message retried after a failure keeps the raw text of the last
            // attempt while it is queued again: the indicator must not show it.
            new[] { RequestMessage(101, OutboxMessageStatus.Pending, RawConnectionStringText) },
            new[] { RequestMessage(101, OutboxMessageStatus.Processing, RawSqlText) },
            new[] { RequestMessage(101, OutboxMessageStatus.Processed) }
        };

        foreach (var messages in scenarios)
        {
            SetOutbox(messages);
            JournalEntry[] journals = messages.Length > 1
                || messages[0].Status == OutboxMessageStatus.Processed
                ? new[] { LedgerEntry(JournalId) }
                : Array.Empty<JournalEntry>();
            SetJournals(journals);

            var status = await DeriveAsync();

            AssertSafeIndicator(status, RawSqlText, RawTimeoutText, RawConnectionStringText);
        }
    }

    // ── FR-014b / FR-014d: derived state and cardinality ─────────────────────

    [Test]
    public async Task Outstanding_confirmation_keeps_operation_pending_not_complete()
    {
        SetOutbox(
            RequestMessage(101, OutboxMessageStatus.Processed),
            ConfirmationMessage(102, JournalId, OutboxMessageStatus.Pending));
        SetJournals(LedgerEntry(JournalId));

        var status = await DeriveAsync();

        status.State.ShouldBe(AssetProcessingState.Pending);
    }

    [Test]
    public async Task Missing_confirmation_after_commit_is_an_integrity_error_with_a_trace_id()
    {
        // The journal is committed but its confirmation message never arrived: not
        // idle, and never implied success just because the request is Processed.
        SetOutbox(RequestMessage(101, OutboxMessageStatus.Processed));
        SetJournals(LedgerEntry(JournalId));

        var status = await DeriveAsync();

        var confirmation = status.Stages.Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        confirmation.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        confirmation.ErrorCode.ShouldNotBeNullOrEmpty();
        confirmation.Message.ShouldNotBeNullOrEmpty();
        confirmation.Message.ShouldMatch("[\u0600-\u06FF]");
        confirmation.TraceId.ShouldNotBeNullOrEmpty();

        status.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        AssertSafeIndicator(status, RawSqlText, RawTimeoutText, RawConnectionStringText);
    }

    [Test]
    public async Task Idle_before_execution_carries_no_error_payload()
    {
        // No request, no journal: the operation has not reached posting yet, so the
        // indicator is idle and reports nothing that looks like a failure.
        var status = await DeriveAsync();

        status.State.ShouldBe(AssetProcessingState.Idle);
        status.Stages.ShouldNotBeEmpty();
        foreach (var stage in status.Stages)
        {
            stage.State.ShouldBe(AssetProcessingState.Idle);
            stage.ErrorCode.ShouldBeNull();
            stage.Message.ShouldBeNull();
        }

        AssertSafeIndicator(status, RawSqlText, RawTimeoutText, RawConnectionStringText);
    }

    // ── FR-014b: the queries expose the same indicator ───────────────────────

    [Test]
    public async Task GetOperationById_exposes_the_safe_indicator()
    {
        SetOperations(Operation());
        SetOutbox(
            RequestMessage(101, OutboxMessageStatus.Processed),
            ConfirmationMessage(102, JournalId, OutboxMessageStatus.Failed, RawTimeoutText));
        SetJournals(LedgerEntry(JournalId));

        var handler = new GetOperationByIdQueryHandler(
            _context.Object, _posting, IdentityService(authorized: true), CurrentUser());

        var result = await handler.Handle(new GetOperationByIdQuery(OperationId), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        var response = result.Value!;
        response.OperationNumber.ShouldBe("ASOP-000042");
        response.Processing.State.ShouldBe(AssetProcessingState.NeedsIntervention);

        var confirmation = response.Processing.Stages
            .Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        confirmation.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        confirmation.ErrorCode.ShouldNotBeNullOrEmpty();
        confirmation.Message.ShouldNotBeNullOrEmpty();
        confirmation.Message.ShouldMatch("[\u0600-\u06FF]");
        confirmation.TraceId.ShouldBe("102");

        AssertSafeIndicator(response.Processing, RawSqlText, RawTimeoutText, RawConnectionStringText);
    }

    [Test]
    public async Task GetOperationById_rejects_a_caller_without_the_type_view_permission()
    {
        SetOperations(Operation());

        var handler = new GetOperationByIdQueryHandler(
            _context.Object, _posting, IdentityService(authorized: false), CurrentUser());

        var result = await handler.Handle(new GetOperationByIdQuery(OperationId), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Category.ShouldBe(ErrorCategory.Authorization);
    }

    [Test]
    public async Task GetProcessingStatus_lists_a_processed_request_with_a_failed_confirmation()
    {
        SetOperations(Operation());
        SetOutbox(
            RequestMessage(101, OutboxMessageStatus.Processed),
            ConfirmationMessage(102, JournalId, OutboxMessageStatus.Failed, RawTimeoutText));
        SetJournals(LedgerEntry(JournalId));

        var handler = new GetProcessingStatusQueryHandler(_context.Object, _posting);

        var result = await handler.Handle(new GetProcessingStatusQuery(), CancellationToken.None);

        var item = result.Items.ShouldHaveSingleItem();
        item.AssetOperationId.ShouldBe(OperationId);
        item.Processing.State.ShouldBe(AssetProcessingState.NeedsIntervention);

        var confirmation = item.Processing.Stages
            .Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        confirmation.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        confirmation.ErrorCode.ShouldNotBeNullOrEmpty();
        confirmation.Message.ShouldNotBeNullOrEmpty();
        confirmation.TraceId.ShouldBe("102");

        AssertSafeIndicator(item.Processing, RawSqlText, RawTimeoutText, RawConnectionStringText);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private Task<AssetOperationProcessingStatus> DeriveAsync() =>
        _posting.DeriveStatusAsync(
            OperationId, [AssetProcessingEffect.Recognition], CancellationToken.None);

    /// <summary>FR-014i invariants for any derived indicator.</summary>
    private static void AssertSafeIndicator(
        AssetOperationProcessingStatus status, params string[] rawTexts)
    {
        foreach (var stage in status.Stages)
        {
            foreach (var raw in rawTexts)
            {
                if (stage.Message is not null)
                    stage.Message.ShouldNotContain(raw);
            }

            if (stage.State == AssetProcessingState.NeedsIntervention)
            {
                stage.ErrorCode.ShouldNotBeNullOrEmpty();
                stage.Message.ShouldNotBeNullOrEmpty();
                stage.Message.ShouldMatch("[\u0600-\u06FF]");
                stage.TraceId.ShouldNotBeNullOrEmpty();
            }

            if (stage.ErrorCode is not null)
            {
                stage.Message.ShouldNotBeNullOrEmpty();
                stage.TraceId.ShouldNotBeNullOrEmpty();
            }
        }
    }

    private void SetOutbox(params OutboxMessage[] messages) =>
        _context.Setup(c => c.OutboxMessages)
            .Returns(messages.AsQueryable().BuildMockForAsync().Object);

    private void SetJournals(params JournalEntry[] entries) =>
        _context.Setup(c => c.JournalEntries)
            .Returns(entries.AsQueryable().BuildMockForAsync().Object);

    private void SetOperations(params AssetOperation[] operations) =>
        _context.Setup(c => c.AssetOperations)
            .Returns(operations.AsQueryable().BuildMockForAsync().Object);

    private static AssetOperation Operation() => new()
    {
        Id = OperationId,
        OperationNumber = "ASOP-000042",
        OperationType = AssetOperationType.Registration,
        Status = AssetOperationStatus.Approved,
        OperationDate = new DateOnly(2026, 3, 1),
        ExecutedById = 7,
        ExecutedAt = DateTimeOffset.UtcNow
    };

    private static JournalEntry LedgerEntry(int journalId) => new()
    {
        Id = journalId,
        SourceType = "AssetOperation",
        SourceId = OperationId,
        SourceAttempt = 1,
        SourceOperation = "Create"
    };

    private static OutboxMessage RequestMessage(
        int id, OutboxMessageStatus status, string? rawError = null) => new()
    {
        Id = id,
        TypeName = RequestTypeName,
        AggregateId = OperationId.ToString(),
        Payload =
            $"{{\"sourceEntityId\":{OperationId},\"sourceEntityType\":\"AssetOperation\"," +
            $"\"assetOperationId\":{OperationId},\"effect\":0,\"sourceAttempt\":1,\"sourceOperation\":\"Create\"}}",
        Status = status,
        ErrorMessage = rawError,
        RetryCount = status == OutboxMessageStatus.Failed ? 5 : 1,
        LastAttemptAt = status == OutboxMessageStatus.Pending && rawError is null
            ? null
            : DateTimeOffset.UtcNow.AddMinutes(-2)
    };

    private static OutboxMessage ConfirmationMessage(
        int id, int journalId, OutboxMessageStatus status, string? rawError = null) => new()
    {
        Id = id,
        TypeName = ConfirmationTypeName,
        AggregateId = journalId.ToString(),
        Payload =
            $"{{\"sourceEntityId\":{journalId},\"journalEntryId\":{journalId},\"journalId\":{journalId}," +
            $"\"sourceType\":\"AssetOperation\",\"sourceId\":{OperationId},\"sourceAttempt\":1," +
            "\"sourceOperation\":\"Create\"}",
        Status = status,
        ErrorMessage = rawError,
        RetryCount = status == OutboxMessageStatus.Failed ? 5 : 0,
        LastAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-1)
    };

    private static IIdentityService IdentityService(bool authorized)
    {
        var mock = new Mock<IIdentityService>();
        mock.Setup(s => s.AuthorizeAsync(It.IsAny<int>(), It.IsAny<string>()))
            .ReturnsAsync(authorized);
        return mock.Object;
    }

    private static IUser CurrentUser()
    {
        var mock = new Mock<IUser>();
        mock.SetupGet(u => u.Id).Returns(7);
        return mock.Object;
    }
}
