using System.Text.Json;
using ERP_Government.Application.Assets.Operations.Commands.ReDriveOperationProcessing;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Operations.Queries.GetOperationById;
using ERP_Government.Application.Assets.Operations.Queries.GetProcessingStatus;
using ERP_Government.Application.Common.Exceptions;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Accounting;
using ERP_Government.Domain.Events.Assets;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Assets.Operations;

/// <summary>
/// FR-014d, FR-014e, FR-014h, FR-014i: a stuck confirmation stays visible, is
/// re-drivable only with permission, and re-driving resets exactly that one message.
/// </summary>
[TestFixture]
public class ConfirmationRecoveryTests : TestBase
{
    private const string RawErrorText = "SqlException: timeout expired; Data Source=secret-host";
    private const string UnrelatedErrorText = "another module's raw failure";

    private int _operationId;
    private int _journalId;
    private int _requestMessageId;
    private int _confirmationMessageId;
    private int _unrelatedMessageId;
    private DateTimeOffset _lastAttemptAt;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        var (fiscalYearId, periodId) = await AssetTestFixtures.CreateOpenPeriodAsync();

        var operation = new AssetOperation
        {
            OperationNumber = "ASOP-CONF-001",
            OperationType = AssetOperationType.Registration,
            OperationDate = new DateOnly(2025, 3, 1),
            Status = AssetOperationStatus.Approved,
            // The monitor lists only executed operations whose effect is unconfirmed.
            ExecutedAt = DateTimeOffset.UtcNow
        };
        await TestApp.AddAsync(operation);
        _operationId = operation.Id;

        // The request already produced the single committed entry; the confirmation for
        // that entry exhausted its bounded retries and stayed Failed.
        var journal = new JournalEntry
        {
            EntryNumber = $"JRN-CONF-{operation.Id}",
            DocumentDate = new DateOnly(2025, 3, 1),
            PeriodId = periodId,
            FiscalYearId = fiscalYearId,
            SourceType = AssetOperationHistory.LedgerSourceType,
            SourceId = operation.Id,
            SourceAttempt = AssetOperationLedgerSource.AttemptFor(AssetJournalEntryType.Recognition),
            SourceOperation = AssetOperationLedgerSource.Create
        };
        await TestApp.AddAsync(journal);
        _journalId = journal.Id;

        _lastAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-15);

        var requestMessage = new OutboxMessage
        {
            TypeName = typeof(AssetOperationPostingRequested).FullName!,
            Payload = JsonSerializer.Serialize(new { effect = (int)AssetJournalEntryType.Recognition }),
            AggregateId = operation.Id.ToString(),
            Status = OutboxMessageStatus.Processed,
            LastAttemptAt = _lastAttemptAt,
            ProcessedAt = _lastAttemptAt
        };
        await TestApp.AddAsync(requestMessage);
        _requestMessageId = requestMessage.Id;

        var confirmationMessage = new OutboxMessage
        {
            TypeName = typeof(JournalEntryPosted).FullName!,
            Payload = JsonSerializer.Serialize(new
            {
                journalId = journal.Id,
                sourceId = operation.Id,
                sourceAttempt = journal.SourceAttempt,
                sourceOperation = AssetOperationLedgerSource.Create,
                sourceType = AssetOperationHistory.LedgerSourceType
            }),
            AggregateId = journal.Id.ToString(),
            Status = OutboxMessageStatus.Failed,
            RetryCount = 3,
            LastAttemptAt = _lastAttemptAt,
            ErrorMessage = RawErrorText,
            LeaseExpiry = DateTimeOffset.UtcNow.AddMinutes(5),
            NextRetryAt = _lastAttemptAt.AddMinutes(1)
        };
        await TestApp.AddAsync(confirmationMessage);
        _confirmationMessageId = confirmationMessage.Id;

        // A different module's failed message sharing the operation's numeric id space:
        // the compound key (AggregateId + TypeName) must keep it out of scope (FR-014d).
        var unrelatedMessage = new OutboxMessage
        {
            TypeName = "ERP_Government.Domain.Events.Billing.InvoiceIssued",
            Payload = "{}",
            AggregateId = operation.Id.ToString(),
            Status = OutboxMessageStatus.Failed,
            RetryCount = 2,
            ErrorMessage = UnrelatedErrorText,
            LastAttemptAt = _lastAttemptAt.AddHours(-1)
        };
        await TestApp.AddAsync(unrelatedMessage);
        _unrelatedMessageId = unrelatedMessage.Id;

        // The operator (re-drive permission) signs in last, so it is the current user
        // when each test starts; the observer is created inside its own test, since a
        // login may not be reused while the user table still holds the first row.
        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.confirmation.redrive@local",
            PermissionCodes.AssetRegistrationsView,
            PermissionCodes.AssetOperationsReDriveProcessing);
    }

    [Test]
    public async Task FailedConfirmation_AfterBoundedRetries_IsVisibleInDetailsAndMonitor()
    {
        var details = await TestApp.SendAsync(new GetOperationByIdQuery(_operationId));
        details.Succeeded.ShouldBeTrue();
        details.Value!.Status.ShouldBe(AssetOperationStatus.Approved);

        var processing = details.Value.Processing;
        processing.State.ShouldBe(AssetProcessingState.NeedsIntervention);

        var requestStage = processing.Stages.Single(s => s.Stage == AssetProcessingStage.PostingRequest);
        requestStage.State.ShouldBe(AssetProcessingState.Complete);
        requestStage.OutboxMessageId.ShouldBe(_requestMessageId);

        var confirmationStage = processing.Stages
            .Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        confirmationStage.Effect.ShouldBe(AssetProcessingEffect.Recognition);
        confirmationStage.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        confirmationStage.LastAttemptAt.ShouldBe(_lastAttemptAt);
        confirmationStage.ErrorCode.ShouldBe("Common.OutboxDeliveryFailed");
        confirmationStage.Message.ShouldNotBeNull();
        confirmationStage.Message.ShouldNotContain(RawErrorText);
        confirmationStage.TraceId.ShouldBe(_confirmationMessageId.ToString());

        var monitor = await TestApp.SendAsync(new GetProcessingStatusQuery());

        var item = monitor.Items.Single(i => i.AssetOperationId == _operationId);
        item.Status.ShouldBe(AssetOperationStatus.Approved);
        item.Processing.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        item.Processing.Stages
            .Single(s => s.Stage == AssetProcessingStage.JournalConfirmation)
            .Message!.ShouldNotContain(RawErrorText);
    }

    [Test]
    public async Task ReDrive_WithoutPermission_IsRefused()
    {
        // The observer holds AssetRegistrations.View but no AssetOperations.ReDriveProcessing.
        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.confirmation.observer@local",
            PermissionCodes.AssetRegistrationsView);

        var redrive = await TestApp.SendAsync(new ReDriveOperationProcessingCommand(
            _operationId, AssetProcessingStage.JournalConfirmation, AssetProcessingEffect.Recognition));
        redrive.Succeeded.ShouldBeFalse();
        redrive.Code.ShouldBe("Request.Forbidden");

        await Should.ThrowAsync<ForbiddenAccessException>(
            () => TestApp.SendAsync(new GetProcessingStatusQuery()));

        var confirmation = await TestApp.FindAsync<OutboxMessage>(_confirmationMessageId);
        confirmation.ShouldNotBeNull();
        confirmation!.Status.ShouldBe(OutboxMessageStatus.Failed);
        confirmation.RetryCount.ShouldBe(3);
    }

    [Test]
    public async Task ReDrive_WithPermission_ResetsOnlyTheFailedConfirmation()
    {
        var redrive = await TestApp.SendAsync(new ReDriveOperationProcessingCommand(
            _operationId, AssetProcessingStage.JournalConfirmation, AssetProcessingEffect.Recognition));
        redrive.Succeeded.ShouldBeTrue();

        var confirmation = await TestApp.FindAsync<OutboxMessage>(_confirmationMessageId);
        confirmation.ShouldNotBeNull();
        confirmation!.Status.ShouldBe(OutboxMessageStatus.Pending);
        confirmation.RetryCount.ShouldBe(0);
        confirmation.ErrorMessage.ShouldBeNull();
        confirmation.NextRetryAt.ShouldBeNull();
        confirmation.LeaseExpiry.ShouldBeNull();
        confirmation.LastAttemptAt.ShouldBe(_lastAttemptAt, "the real attempt time is kept for the operator (FR-014b)");

        // The Processed request is never re-run (FR-014e).
        var request = await TestApp.FindAsync<OutboxMessage>(_requestMessageId);
        request.ShouldNotBeNull();
        request!.Status.ShouldBe(OutboxMessageStatus.Processed);

        // Another module's failed message stays failed, retries untouched (FR-014e).
        var unrelated = await TestApp.FindAsync<OutboxMessage>(_unrelatedMessageId);
        unrelated.ShouldNotBeNull();
        unrelated!.Status.ShouldBe(OutboxMessageStatus.Failed);
        unrelated.RetryCount.ShouldBe(2);
        unrelated.ErrorMessage.ShouldBe(UnrelatedErrorText);

        // One journal only: the confirmation is resolved through its source tuple, so
        // re-driving it can never produce a second entry (FR-014h).
        var journals = await TestApp.WhereAsync<JournalEntry>(
            e => e.SourceId == _operationId && e.SourceType == "AssetOperation");
        journals.Count.ShouldBe(1);

        var details = await TestApp.SendAsync(new GetOperationByIdQuery(_operationId));
        details.Succeeded.ShouldBeTrue();
        details.Value!.Status.ShouldBe(
            AssetOperationStatus.Approved,
            "the operation must not complete until the confirmation is re-processed (FR-014h)");
        details.Value.Processing.State.ShouldNotBe(AssetProcessingState.NeedsIntervention);
    }

    [Test]
    public async Task RepeatedReDrive_IsRejectedAndNeverProducesASecondJournal()
    {
        var first = await TestApp.SendAsync(new ReDriveOperationProcessingCommand(
            _operationId, AssetProcessingStage.JournalConfirmation, AssetProcessingEffect.Recognition));
        first.Succeeded.ShouldBeTrue();

        // The reset message is no longer Failed, so a second attempt is refused instead
        // of silently resetting it again (FR-014c, FR-014h).
        var second = await TestApp.SendAsync(new ReDriveOperationProcessingCommand(
            _operationId, AssetProcessingStage.JournalConfirmation, AssetProcessingEffect.Recognition));
        second.Succeeded.ShouldBeFalse();
        second.Code.ShouldBe("Assets.OperationNotBlocked");

        var journals = await TestApp.WhereAsync<JournalEntry>(
            e => e.SourceId == _operationId && e.SourceType == "AssetOperation");
        journals.Count.ShouldBe(1);

        var operation = await TestApp.FindAsync<AssetOperation>(_operationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Approved);
    }

    [Test]
    public async Task DuplicateConfirmationDelivery_IsIdempotent()
    {
        JournalEntryPosted CreateNotification() => new()
        {
            SourceEntityId = _journalId,
            OccurredAt = DateTimeOffset.UtcNow,
            JournalEntryId = _journalId,
            SourceType = AssetOperationHistory.LedgerSourceType,
            SourceId = _operationId,
            SourceAttempt = AssetOperationLedgerSource.AttemptFor(AssetJournalEntryType.Recognition),
            SourceOperation = AssetOperationLedgerSource.Create
        };

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

            // The same confirmation delivered twice, as the outbox would on a redelivery.
            await mediator.Publish(CreateNotification());
            await mediator.Publish(CreateNotification());
        }

        var journals = await TestApp.WhereAsync<JournalEntry>(
            e => e.SourceId == _operationId && e.SourceType == "AssetOperation");
        journals.Count.ShouldBe(1);

        var operation = await TestApp.FindAsync<AssetOperation>(_operationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(
            AssetOperationStatus.Approved,
            "a duplicate delivery must not complete the operation a second time (FR-014h)");

        var confirmations = await TestApp.WhereAsync<OutboxMessage>(
            m => m.AggregateId == _journalId.ToString()
                && m.TypeName.Contains("JournalEntryPosted", StringComparison.Ordinal));
        confirmations.Count.ShouldBe(1);
    }
}
