using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Assets;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-014d, data-model §17.2: the posting request resolves on the operation's
/// compound key (<c>AggregateId</c> + request <c>TypeName</c>), each required
/// confirmation on the journal's compound key with its payload verified against
/// the ledger source tuple, and neither depends on the journal-link row.
/// Cardinality is exact: idle before execution, an integrity error when a
/// required message is missing after commit, ambiguous on duplicates — never a
/// first-match fallback.
/// </summary>
[TestFixture]
public class PostingMessageResolutionTests
{
    private AssetOperationTestData _data = null!;
    private AssetOperationPostingMessage _posting = null!;

    [SetUp]
    public void SetUp()
    {
        _data = new AssetOperationTestData();
        _posting = new AssetOperationPostingMessage(_data.Context);
    }

    [TearDown]
    public void TearDown() => _data.Dispose();

    // ── FR-014d: the request is resolved by operation id AND type name ───────

    [Test]
    public async Task Request_resolves_on_the_operation_aggregate_id_and_the_request_type_name()
    {
        var operation = _data.Operation();
        var message = _data.PostingRequest(operation, OutboxMessageStatus.Processed);

        var resolution = await RequestAsync(operation.Id);

        resolution.IsIdle.ShouldBeFalse();
        resolution.IsAmbiguous.ShouldBeFalse();
        var stage = resolution.Status!;
        stage.Stage.ShouldBe(AssetProcessingStage.PostingRequest);
        stage.Effect.ShouldBe(AssetProcessingEffect.Recognition);
        stage.State.ShouldBe(AssetProcessingState.Complete);
        stage.OutboxMessageId.ShouldBe(message.Id);
    }

    [Test]
    public async Task Request_is_idle_when_no_message_exists()
    {
        var operation = _data.Operation();

        var resolution = await RequestAsync(operation.Id);

        resolution.IsIdle.ShouldBeTrue();
        resolution.MatchCount.ShouldBe(0);
        resolution.Status.ShouldBeNull();

        (await DeriveAsync(operation.Id)).State.ShouldBe(AssetProcessingState.Idle);
    }

    [Test]
    public async Task A_confirmation_keyed_on_the_operation_aggregate_is_not_a_request()
    {
        // The right aggregate id, the wrong type name: the compound key is what
        // separates this operation's request from confirmations sharing its id space.
        var operation = _data.Operation();
        var other = _data.Operation();
        var foreignJournal = _data.LedgerEntry(other, AssetJournalEntryType.Recognition);
        _data.Message(
            AssetOperationTestData.ConfirmationTypeName,
            operation.Id.ToString(),
            AssetOperationTestData.ConfirmationPayload(foreignJournal.Id, other.Id));

        var resolution = await RequestAsync(operation.Id);

        resolution.IsIdle.ShouldBeTrue();
        (await DeriveAsync(operation.Id)).State.ShouldBe(AssetProcessingState.Idle);
    }

    [Test]
    public async Task A_request_keyed_on_another_aggregate_is_not_this_operations_request()
    {
        // The right type name, another module's aggregate id: aggregate id alone
        // would accept it, the compound key does not (FR-014d).
        var operation = _data.Operation();
        _data.Message(
            AssetOperationTestData.RequestTypeName,
            "999999",
            AssetOperationTestData.RequestPayload(999_999));

        var resolution = await RequestAsync(operation.Id);

        resolution.IsIdle.ShouldBeTrue();
        (await DeriveAsync(operation.Id)).State.ShouldBe(AssetProcessingState.Idle);
    }

    [Test]
    public async Task Duplicate_requests_are_ambiguous_never_a_first_match()
    {
        var operation = _data.Operation();
        var first = _data.PostingRequest(operation, OutboxMessageStatus.Processed);
        _data.PostingRequest(operation, OutboxMessageStatus.Failed);

        var resolution = await RequestAsync(operation.Id);

        resolution.IsAmbiguous.ShouldBeTrue();
        resolution.MatchCount.ShouldBe(2);
        resolution.MessageId.ShouldBe(first.Id);

        // Ambiguous must never read as idle — idle implies nothing is wrong.
        var stage = (await DeriveAsync(operation.Id)).Stages
            .Single(s => s.Stage == AssetProcessingStage.PostingRequest);
        stage.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        stage.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageAmbiguous);
        stage.TraceId.ShouldBe(first.Id.ToString());
    }

    // ── FR-014d: confirmations are resolved by journal id AND type name ─────

    [Test]
    public async Task Confirmation_resolves_on_the_journal_aggregate_id_and_the_confirmation_type_name()
    {
        var operation = _data.Operation();
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        var confirmation = _data.Confirmation(operation, journal);
        _data.Link(operation, journal, AssetJournalEntryType.Recognition);

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        resolution.Effect.ShouldBe(AssetProcessingEffect.Recognition);
        resolution.IsMissing.ShouldBeFalse();
        resolution.IsPayloadMismatch.ShouldBeFalse();
        resolution.MessageId.ShouldBe(confirmation.Id);
        resolution.Status!.Stage.ShouldBe(AssetProcessingStage.JournalConfirmation);
        resolution.Status.State.ShouldBe(AssetProcessingState.Complete);
        resolution.Status.OutboxMessageId.ShouldBe(confirmation.Id);
    }

    [Test]
    public async Task Confirmation_resolves_even_when_the_link_row_was_never_saved()
    {
        // The ledger source tuple is the authority: a committed journal whose
        // AssetOperationJournalEntries row is not persisted yet must still resolve,
        // and a failed confirmation must not hide behind the absent link.
        var operation = _data.Operation();
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        var confirmation = _data.Confirmation(operation, journal, OutboxMessageStatus.Failed);

        _data.Table<AssetOperationJournalEntry>().ShouldBeEmpty();

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        resolution.IsMissing.ShouldBeFalse();
        resolution.IsPayloadMismatch.ShouldBeFalse();
        resolution.MessageId.ShouldBe(confirmation.Id);
        resolution.Status!.State.ShouldBe(AssetProcessingState.NeedsIntervention);
    }

    [Test]
    public async Task A_confirmation_for_another_operations_journal_is_not_resolved_for_this_one()
    {
        var operation = _data.Operation();
        var other = _data.Operation();
        var foreignJournal = _data.LedgerEntry(other, AssetJournalEntryType.Recognition);
        _data.Confirmation(other, foreignJournal);

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        // No journal under this operation's source tuple: not reached, so the
        // other operation's confirmation and journal stay invisible here.
        resolution.IsNotReached.ShouldBeTrue();
        resolution.IsMissing.ShouldBeFalse();
        resolution.Status.ShouldBeNull();
    }

    [Test]
    public async Task A_request_message_keyed_on_the_journal_aggregate_is_not_a_confirmation()
    {
        // The right aggregate id, the wrong type name: the request can never stand
        // in for its own confirmation.
        var operation = _data.Operation();
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        _data.Message(
            AssetOperationTestData.RequestTypeName,
            journal.Id.ToString(),
            AssetOperationTestData.RequestPayload(operation.Id));

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        resolution.IsMissing.ShouldBeTrue();
        resolution.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageNotFound);
        resolution.Status.ShouldBeNull();
    }

    [Test]
    public async Task Each_required_effect_resolves_its_own_journal_and_confirmation()
    {
        var operation = _data.Operation();
        var recognition = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        var depreciation = _data.LedgerEntry(operation, AssetJournalEntryType.Depreciation);
        var recognitionConfirmation = _data.Confirmation(operation, recognition);
        var depreciationConfirmation = _data.Confirmation(
            operation,
            depreciation,
            payload: AssetOperationTestData.ConfirmationPayload(
                depreciation.Id,
                operation.Id,
                attempt: AssetOperationLedgerSource.AttemptFor(AssetJournalEntryType.Depreciation)));

        var resolutions = await _posting.ResolveConfirmationsAsync(
            operation.Id,
            [AssetProcessingEffect.Recognition, AssetProcessingEffect.Depreciation],
            CancellationToken.None);

        resolutions.Count.ShouldBe(2);
        var resolvedRecognition = resolutions.Single(r => r.Effect == AssetProcessingEffect.Recognition);
        var resolvedDepreciation = resolutions.Single(r => r.Effect == AssetProcessingEffect.Depreciation);
        resolvedRecognition.Status!.OutboxMessageId.ShouldBe(recognitionConfirmation.Id);
        resolvedDepreciation.Status!.OutboxMessageId.ShouldBe(depreciationConfirmation.Id);
        resolvedRecognition.Status.State.ShouldBe(AssetProcessingState.Complete);
        resolvedDepreciation.Status.State.ShouldBe(AssetProcessingState.Complete);
    }

    [Test]
    public async Task Two_committed_journals_for_one_effect_are_ambiguous()
    {
        var operation = _data.Operation();
        _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        resolution.IsAmbiguous.ShouldBeTrue();
        resolution.IsMissing.ShouldBeFalse();
        resolution.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageAmbiguous);
    }

    // ── FR-014d: payload verified against the journal and the operation ─────

    [TestCase("journal-id")]
    [TestCase("source-id")]
    [TestCase("omitted-source-id")]
    [TestCase("attempt")]
    [TestCase("source-operation")]
    [TestCase("source-type")]
    [TestCase("unparseable")]
    public async Task A_payload_that_contradicts_the_ledger_source_tuple_is_a_mismatch(string kind)
    {
        var operation = _data.Operation();
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);

        var payload = kind switch
        {
            "journal-id" => AssetOperationTestData.ConfirmationPayload(journal.Id + 100, operation.Id),
            "source-id" => AssetOperationTestData.ConfirmationPayload(journal.Id, operation.Id + 1),
            "omitted-source-id" => AssetOperationTestData.ConfirmationPayload(journal.Id, sourceId: null),
            "attempt" => AssetOperationTestData.ConfirmationPayload(journal.Id, operation.Id, attempt: 2),
            "source-operation" => AssetOperationTestData.ConfirmationPayload(
                journal.Id, operation.Id, sourceOperation: AssetOperationLedgerSource.Reverse),
            "source-type" => AssetOperationTestData.ConfirmationPayload(
                journal.Id, operation.Id, sourceType: "UnknownAssetSource"),
            _ => "not-a-json-payload"
        };

        _data.Confirmation(operation, journal, payload: payload);

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        resolution.IsPayloadMismatch.ShouldBeTrue();
        resolution.IsMissing.ShouldBeFalse();
        resolution.MessageId.ShouldNotBeNull();
        resolution.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageNotFound);

        var stage = (await DeriveAsync(operation.Id)).Stages
            .Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        stage.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        stage.ErrorCode.ShouldNotBeNullOrEmpty();
        stage.Message.ShouldNotBeNullOrEmpty();
        stage.Message.ShouldMatch("[؀-ۿ]");
        stage.TraceId.ShouldNotBeNullOrEmpty();
    }

    [Test]
    public async Task A_confirmation_matching_the_tuple_resolves_where_the_mismatched_one_does_not()
    {
        // The control case for the mismatch sweep: the exact payload is accepted.
        var operation = _data.Operation();
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        var confirmation = _data.Confirmation(operation, journal);

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        resolution.IsPayloadMismatch.ShouldBeFalse();
        resolution.MessageId.ShouldBe(confirmation.Id);
        resolution.Status!.State.ShouldBe(AssetProcessingState.Complete);
    }

    // ── §17.2 cardinality: idle before execution, errors after commit ───────

    [Test]
    public async Task Before_execution_every_stage_is_idle()
    {
        var operation = _data.Operation();

        var request = await RequestAsync(operation.Id);
        request.IsIdle.ShouldBeTrue();

        var confirmation = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();
        confirmation.IsNotReached.ShouldBeTrue();

        var status = await DeriveAsync(operation.Id);
        status.State.ShouldBe(AssetProcessingState.Idle);
        status.Stages.ShouldNotBeEmpty();
        foreach (var stage in status.Stages)
        {
            stage.State.ShouldBe(AssetProcessingState.Idle);
            stage.ErrorCode.ShouldBeNull();
            stage.Message.ShouldBeNull();
            stage.TraceId.ShouldBeNull();
        }
    }

    [Test]
    public async Task An_in_flight_request_keeps_the_confirmation_idle_until_the_journal_commits()
    {
        var operation = _data.Operation();
        _data.PostingRequest(operation, OutboxMessageStatus.Pending);

        var status = await DeriveAsync(operation.Id);

        status.State.ShouldBe(AssetProcessingState.Pending);
        var request = status.Stages.Single(s => s.Stage == AssetProcessingStage.PostingRequest);
        request.State.ShouldBe(AssetProcessingState.Pending);
        var confirmation = status.Stages.Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        confirmation.State.ShouldBe(AssetProcessingState.Idle);
        confirmation.ErrorCode.ShouldBeNull();
    }

    [Test]
    public async Task A_committed_journal_without_its_confirmation_is_missing_not_idle()
    {
        // The request succeeded and the journal committed, so the confirmation was
        // required in the same transaction: its absence is an integrity error, and
        // the Processed request must not mask it (data-model §17.2).
        var operation = _data.Operation();
        var request = _data.PostingRequest(operation, OutboxMessageStatus.Processed);
        _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        resolution.IsMissing.ShouldBeTrue();
        resolution.IsNotReached.ShouldBeFalse();
        resolution.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageNotFound);

        var status = await DeriveAsync(operation.Id);
        status.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        var confirmation = status.Stages.Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        confirmation.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        confirmation.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageNotFound);
        confirmation.Message.ShouldNotBeNullOrEmpty();
        confirmation.Message.ShouldMatch("[؀-ۿ]");
        confirmation.TraceId.ShouldBe(request.Id.ToString());
    }

    [Test]
    public async Task A_processed_request_without_a_committed_journal_never_reads_as_success()
    {
        // A Processed request cannot complete an operation whose effect never
        // reached the ledger (FR-014a, data-model §17.2).
        var operation = _data.Operation();
        _data.PostingRequest(operation, OutboxMessageStatus.Processed);

        var status = await DeriveAsync(operation.Id);

        status.State.ShouldNotBe(AssetProcessingState.Complete);
        status.State.ShouldNotBe(AssetProcessingState.Idle);
        status.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        var confirmation = status.Stages.Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        confirmation.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        confirmation.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageNotFound);
    }

    [Test]
    public async Task Duplicate_confirmations_are_ambiguous_never_a_first_match()
    {
        var operation = _data.Operation();
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        var first = _data.Confirmation(operation, journal, OutboxMessageStatus.Failed);
        _data.Confirmation(operation, journal, OutboxMessageStatus.Processed);

        var resolution = (await ConfirmationsAsync(operation.Id)).ShouldHaveSingleItem();

        // Even with one Failed and one Processed twin, there is no picking a winner.
        resolution.IsAmbiguous.ShouldBeTrue();
        resolution.MessageId.ShouldBe(first.Id);
        resolution.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageAmbiguous);

        var stage = (await DeriveAsync(operation.Id)).Stages
            .Single(s => s.Stage == AssetProcessingStage.JournalConfirmation);
        stage.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        stage.ErrorCode.ShouldBe(ErrorCodes.Assets.OutboxMessageAmbiguous);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<AssetOperationRequestResolution> RequestAsync(int operationId) =>
        _posting.ResolveRequestAsync(operationId, CancellationToken.None);

    private Task<IReadOnlyList<AssetJournalConfirmationResolution>> ConfirmationsAsync(int operationId) =>
        _posting.ResolveConfirmationsAsync(
            operationId, [AssetProcessingEffect.Recognition], CancellationToken.None);

    private Task<AssetOperationProcessingStatus> DeriveAsync(int operationId) =>
        _posting.DeriveStatusAsync(
            operationId, [AssetProcessingEffect.Recognition], CancellationToken.None);
}
