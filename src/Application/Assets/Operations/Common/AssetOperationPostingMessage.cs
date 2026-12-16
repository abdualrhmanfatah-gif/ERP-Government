using System.Text.Json;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Assets;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Common;

/// <summary>
/// One processing stage of an operation's posting pipeline (data-model §17.2).
/// </summary>
public enum AssetProcessingStage
{
    /// <summary>The outbox message asking the ledger handler to produce an entry.</summary>
    PostingRequest,

    /// <summary>The <c>JournalEntryPosted</c> confirmation for one committed entry.</summary>
    JournalConfirmation
}

/// <summary>Which required ledger effect a stage belongs to.</summary>
public enum AssetProcessingEffect
{
    Recognition,
    Depreciation,
    Disposal,
    Revaluation,
    Impairment,
    Reversal,
    CostAddition
}

/// <summary>Derived health of one stage. Never a stored status.</summary>
public enum AssetProcessingState
{
    /// <summary>No message yet — the stage has not been reached.</summary>
    Idle,

    /// <summary>Queued or in flight; not yet resolved.</summary>
    Pending,

    /// <summary>Attempted and failed, and awaiting intervention.</summary>
    NeedsIntervention,

    /// <summary>Resolved successfully.</summary>
    Complete
}

/// <summary>
/// Maps between the ledger's effect identity and the indicator's effect labels. The
/// two enums carry the same members, but the mapping is declared rather than cast so
/// neither can drift without a compile-time failure at this seam.
/// </summary>
public static class AssetProcessingEffects
{
    public static AssetProcessingEffect FromJournalEntryType(AssetJournalEntryType entryType) => entryType switch
    {
        AssetJournalEntryType.Recognition => AssetProcessingEffect.Recognition,
        AssetJournalEntryType.Depreciation => AssetProcessingEffect.Depreciation,
        AssetJournalEntryType.Disposal => AssetProcessingEffect.Disposal,
        AssetJournalEntryType.Revaluation => AssetProcessingEffect.Revaluation,
        AssetJournalEntryType.Impairment => AssetProcessingEffect.Impairment,
        AssetJournalEntryType.Reversal => AssetProcessingEffect.Reversal,
        AssetJournalEntryType.CostAddition => AssetProcessingEffect.CostAddition,
        _ => throw new ArgumentOutOfRangeException(nameof(entryType), entryType, "Unknown financial effect.")
    };

    public static AssetJournalEntryType ToJournalEntryType(AssetProcessingEffect effect) => effect switch
    {
        AssetProcessingEffect.Recognition => AssetJournalEntryType.Recognition,
        AssetProcessingEffect.Depreciation => AssetJournalEntryType.Depreciation,
        AssetProcessingEffect.Disposal => AssetJournalEntryType.Disposal,
        AssetProcessingEffect.Revaluation => AssetJournalEntryType.Revaluation,
        AssetProcessingEffect.Impairment => AssetJournalEntryType.Impairment,
        AssetProcessingEffect.Reversal => AssetJournalEntryType.Reversal,
        AssetProcessingEffect.CostAddition => AssetJournalEntryType.CostAddition,
        _ => throw new ArgumentOutOfRangeException(nameof(effect), effect, "Unknown financial effect.")
    };
}

/// <summary>
/// One resolved stage. Carries no raw exception text, ever (FR-014i): the code,
/// the Arabic message, and the trace id stand in for it, and the raw text stays in
/// the processor's structured log reachable by that id.
/// </summary>
public record AssetProcessingStageStatus(
    AssetProcessingStage Stage,
    AssetProcessingEffect Effect,
    AssetProcessingState State,
    int? OutboxMessageId,
    DateTimeOffset? LastAttemptAt,
    string? ErrorCode,
    string? Message,
    string? TraceId,
    int RetryCount);

/// <summary>The derived indicator for one operation (FR-014b).</summary>
public record AssetOperationProcessingStatus(
    int AssetOperationId,
    IReadOnlyList<AssetProcessingStageStatus> Stages)
{
    /// <summary>
    /// The operation-level presentation, following data-model §15: any terminally
    /// failed stage needs intervention; otherwise an outstanding attempted stage is
    /// retrying, an operation with an unconfirmed required effect is never complete
    /// even when its request already succeeded, and only all-confirmed is complete
    /// (FR-014b, FR-014h). Before execution every stage is idle.
    /// </summary>
    public AssetProcessingState State
    {
        get
        {
            if (Stages.Any(s => s.State == AssetProcessingState.NeedsIntervention))
                return AssetProcessingState.NeedsIntervention;

            if (Stages.Count > 0 && Stages.All(s => s.State == AssetProcessingState.Complete))
                return AssetProcessingState.Complete;

            if (Stages.Any(s => s.State == AssetProcessingState.Pending))
                return AssetProcessingState.Pending;

            // Nothing failed and nothing attempted, but a required effect is still
            // outstanding: partially confirmed, therefore not complete (FR-014h).
            return Stages.Any(s => s.State == AssetProcessingState.Complete)
                ? AssetProcessingState.Pending
                : AssetProcessingState.Idle;
        }
    }
}

/// <summary>
/// Resolves the request and each required confirmation for an operation's posting
/// (FR-014d, research D16, data-model §17.2).
/// </summary>
/// <remarks>
/// <para>
/// The request is found by the operation's compound key — aggregate id <em>and</em>
/// posting <c>TypeName</c> — never by aggregate id alone, because other modules'
/// events share the operation id space.
/// </para>
/// <para>
/// Each required effect is found through the ledger source tuple
/// <c>(AssetOperation, operationId, attempt, Create|Reverse)</c>, and each committed
/// journal's confirmation by <c>(journalId, JournalEntryPosted)</c> with its payload
/// verified against the journal. Resolution does not depend on the journal-link row
/// existing: a missing link must not hide a failed confirmation.
/// </para>
/// <para>
/// Cardinality is exact. Zero requests before execution is <em>idle</em>; a required
/// confirmation whose journal is committed but whose message is absent is a
/// <em>missing required message</em> — an integrity error, never success; multiple
/// matches are ambiguous. There is no first-match fallback.
/// </para>
/// </remarks>
public class AssetOperationPostingMessage(
    IApplicationDbContext context) : IAssetOperationPostingMessage
{
    private const string JournalPostedTypeName = "JournalEntryPosted";

    public async Task<AssetOperationRequestResolution> ResolveRequestAsync(
        int operationId, CancellationToken ct)
    {
        var matches = await context.OutboxMessages
            .AsNoTracking()
            .Where(m =>
                m.AggregateId == operationId.ToString()
                && m.TypeName.Contains(AssetOperationHistory.PostingRequestEventName))
            .OrderBy(m => m.Id)
            .ToListAsync(ct);

        return matches.Count switch
        {
            0 => AssetOperationRequestResolution.Idle,
            1 => AssetOperationRequestResolution.Found(ToStageStatus(
                AssetProcessingStage.PostingRequest, RequestEffect(matches[0]), matches[0])),
            _ => AssetOperationRequestResolution.Ambiguous(matches.Count) with { MessageId = matches[0].Id },
        };
    }

    public async Task<IReadOnlyList<AssetJournalConfirmationResolution>> ResolveConfirmationsAsync(
        int operationId,
        IReadOnlyCollection<AssetProcessingEffect> requiredEffects,
        CancellationToken ct)
    {
        // The ledger source tuple is the authority, not the journal-link row: a
        // produced entry may be committed while its link row is not yet saved.
        var journals = await context.JournalEntries
            .AsNoTracking()
            .Where(e =>
                e.SourceType == AssetOperationHistory.LedgerSourceType
                && e.SourceId == operationId)
            .OrderBy(e => e.Id)
            .ToListAsync(ct);

        var results = new List<AssetJournalConfirmationResolution>();

        foreach (var effect in requiredEffects)
        {
            // The attempt number identifies the effect inside the tuple, and
            // SourceOperation is Create|Reverse for the whole operation, so the
            // attempt alone selects this effect's entry (research D16). More than
            // one candidate is ambiguous, never a first-match pick.
            var candidates = journals
                .Where(j => MatchesEffect(j, effect))
                .ToList();

            if (candidates.Count == 0)
            {
                // No committed journal: the effect has not been reached yet, which
                // is idle before execution — not a missing required message.
                results.Add(AssetJournalConfirmationResolution.NotReached(effect));
                continue;
            }

            if (candidates.Count > 1)
            {
                results.Add(AssetJournalConfirmationResolution.Ambiguous(effect, candidates.Count));
                continue;
            }

            var journal = candidates[0];
            var messages = await context.OutboxMessages
                .AsNoTracking()
                .Where(m =>
                    m.AggregateId == journal.Id.ToString()
                    && m.TypeName.Contains(JournalPostedTypeName))
                .OrderBy(m => m.Id)
                .ToListAsync(ct);

            if (messages.Count == 0)
            {
                // The journal is committed, so its confirmation was required in the
                // same transaction and its absence is an integrity error (FR-014d,
                // data-model §17.2) — never success and never idle.
                results.Add(AssetJournalConfirmationResolution.Missing(effect));
                continue;
            }

            if (messages.Count > 1)
            {
                results.Add(AssetJournalConfirmationResolution.Ambiguous(effect, messages.Count)
                    with { MessageId = messages[0].Id });
                continue;
            }

            if (!PayloadMatches(messages[0], journal, operationId))
            {
                results.Add(AssetJournalConfirmationResolution.PayloadMismatch(effect)
                    with { MessageId = messages[0].Id });
                continue;
            }

            results.Add(AssetJournalConfirmationResolution.Found(
                effect,
                ToStageStatus(AssetProcessingStage.JournalConfirmation, effect, messages[0])));
        }

        return results;
    }

    public async Task<AssetOperationProcessingStatus> DeriveStatusAsync(
        int operationId,
        IReadOnlyCollection<AssetProcessingEffect> requiredEffects,
        CancellationToken ct)
    {
        var request = await ResolveRequestAsync(operationId, ct);
        var fallbackEffect = requiredEffects.Count > 0
            ? requiredEffects.First()
            : AssetProcessingEffect.Recognition;

        var requestStatus = request.Status;
        if (requestStatus is null)
        {
            // An ambiguous match must never read as idle — that would imply success —
            // while a genuinely absent request is idle before execution.
            requestStatus = request.IsAmbiguous
                ? IntegrityStage(
                    AssetProcessingStage.PostingRequest,
                    fallbackEffect,
                    ErrorCodes.Assets.OutboxMessageAmbiguous,
                    $"توجد {request.MatchCount} رسائل لطلب الترحيل لهذه العملية؛ لا يمكن تحديد أيها",
                    request.MessageId)
                : new AssetProcessingStageStatus(
                    AssetProcessingStage.PostingRequest,
                    fallbackEffect,
                    AssetProcessingState.Idle,
                    null, null, null, null, null, 0);
        }

        var stages = new List<AssetProcessingStageStatus> { requestStatus };

        var confirmations = await ResolveConfirmationsAsync(operationId, requiredEffects, ct);
        foreach (var confirmation in confirmations)
        {
            stages.Add(confirmation.Status ?? ConfirmationStage(confirmation, requestStatus));
        }

        return new AssetOperationProcessingStatus(operationId, stages);
    }

    public async Task<Result> ResetFailedMessageAsync(int messageId, CancellationToken ct)
    {
        var message = await context.OutboxMessages
            .FirstOrDefaultAsync(m => m.Id == messageId, ct);

        if (message is null)
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageNotFound, ErrorCategory.NotFound,
                "رسالة صندوق الصادر غير موجودة");

        if (message.Status != OutboxMessageStatus.Failed)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotBlocked, ErrorCategory.BusinessRule,
                "الرسالة ليست في حالة فشل");

        // The same reset the outbox endpoint performs (OutboxEndpoints.ResetOutboxMessage):
        // status, retry bookkeeping, stored error text, and the lease. Clearing
        // LeaseExpiry is what makes the reset effective at all — the claim query skips
        // messages whose lease has not expired (FR-014c, research D15, T013).
        // LastAttemptAt is deliberately kept so the operator still sees when the last
        // attempt actually ran (FR-014b).
        message.Status = OutboxMessageStatus.Pending;
        message.RetryCount = 0;
        message.ErrorMessage = null;
        message.NextRetryAt = null;
        message.LeaseExpiry = null;

        await context.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>
    /// A confirmation that was never resolved: idle while the request has not been
    /// processed, an integrity error once it has (FR-014d, data-model §17.2).
    /// </summary>
    private static AssetProcessingStageStatus ConfirmationStage(
        AssetJournalConfirmationResolution resolution,
        AssetProcessingStageStatus requestStatus)
    {
        if (resolution.IsNotReached && requestStatus.State != AssetProcessingState.Complete)
            return new AssetProcessingStageStatus(
                AssetProcessingStage.JournalConfirmation,
                resolution.Effect,
                AssetProcessingState.Idle,
                null, null, null, null, requestStatus.TraceId, 0);

        return IntegrityStage(
            AssetProcessingStage.JournalConfirmation,
            resolution.Effect,
            resolution.ErrorCode ?? ErrorCodes.Assets.OutboxMessageNotFound,
            resolution.ErrorMessage ?? "رسالة تأكيد الترحيل المحاسبي مفقودة لهذه العملية؛ يتطلب هذا الأمر تدخلاً",
            resolution.MessageId ?? ParseTraceId(requestStatus.TraceId));
    }

    /// <summary>
    /// An integrity failure carries the code and a safe Arabic message; its trace id is
    /// the message that belongs to the stage, or — when the message itself is the thing
    /// that is missing — the operation's request message, which is the anchor every
    /// confirmed pipeline has in the outbox (FR-014i).
    /// </summary>
    private static AssetProcessingStageStatus IntegrityStage(
        AssetProcessingStage stage,
        AssetProcessingEffect effect,
        string errorCode,
        string message,
        int? messageId) =>
        new(
            stage,
            effect,
            AssetProcessingState.NeedsIntervention,
            null,
            null,
            errorCode,
            message,
            messageId?.ToString(),
            0);

    private static int? ParseTraceId(string? traceId) =>
        int.TryParse(traceId, out var id) ? id : null;

    private static bool MatchesEffect(
        ERP_Government.Domain.Accounting.Entities.JournalEntry journal, AssetProcessingEffect effect)
    {
        // The effect is identified by the source attempt inside the stable tuple, so
        // a retry reuses the same entry rather than creating a second one (D16).
        return journal.SourceAttempt == AssetOperationLedgerSource.AttemptFor(
            AssetProcessingEffects.ToJournalEntryType(effect));
    }

    /// <summary>
    /// The effect the request message asks for, read from its payload so the indicator
    /// reports the real effect instead of assuming one (FR-014d).
    /// </summary>
    private static AssetProcessingEffect RequestEffect(OutboxMessage message)
    {
        try
        {
            using var document = JsonDocument.Parse(message.Payload);
            var root = document.RootElement;

            var raw = ReadInt(root, "effect");
            if (raw is not null && Enum.IsDefined(typeof(AssetJournalEntryType), raw.Value))
                return AssetProcessingEffects.FromJournalEntryType((AssetJournalEntryType)raw.Value);
        }
        catch (JsonException)
        {
            // An unreadable payload falls back to the plain request effect; the
            // request is still resolved by its compound key.
        }

        return AssetProcessingEffect.Recognition;
    }

    private static bool PayloadMatches(
        OutboxMessage message,
        ERP_Government.Domain.Accounting.Entities.JournalEntry journal,
        int operationId)
    {
        // Resolving by aggregate id alone would accept a confirmation belonging to a
        // different entry, so the payload is parsed and the source tuple verified
        // against the journal and the operation (FR-014d). This runs even when the
        // asset journal-link row has not been saved yet.
        try
        {
            using var document = JsonDocument.Parse(message.Payload);
            var root = document.RootElement;

            var journalId = ReadInt(root, "journalId") ?? ReadInt(root, "JournalEntryId");
            if (journalId != journal.Id)
                return false;

            var sourceId = ReadInt(root, "sourceId") ?? ReadInt(root, "SourceId");
            if (sourceId != operationId)
                return false;

            // The rest of the ledger source tuple, verified whenever the payload
            // carries it: a confirmation tagged with another attempt, operation, or
            // source type belongs to a different effect (research D16).
            var sourceAttempt = ReadInt(root, "sourceAttempt") ?? ReadInt(root, "SourceAttempt");
            if (sourceAttempt is not null && sourceAttempt != journal.SourceAttempt)
                return false;

            var sourceOperation = ReadString(root, "sourceOperation") ?? ReadString(root, "SourceOperation");
            if (sourceOperation is not null
                && !string.Equals(sourceOperation, journal.SourceOperation, StringComparison.OrdinalIgnoreCase))
                return false;

            var sourceType = ReadString(root, "sourceType") ?? ReadString(root, "SourceType");
            if (sourceType is not null
                && !string.Equals(sourceType, AssetOperationHistory.LedgerSourceType, StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static int? ReadInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : null;

    private static string? ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static AssetProcessingStageStatus ToStageStatus(
        AssetProcessingStage stage, AssetProcessingEffect effect, OutboxMessage message)
    {
        var state = message.Status switch
        {
            OutboxMessageStatus.Processed => AssetProcessingState.Complete,
            OutboxMessageStatus.Failed => AssetProcessingState.NeedsIntervention,
            _ => AssetProcessingState.Pending
        };

        return new AssetProcessingStageStatus(
            stage,
            effect,
            state,
            message.Id,
            message.LastAttemptAt,
            // FR-014i: the raw exception text never leaves the server. A safe code
            // and Arabic message stand in for it, and the message id is the trace id
            // under which the raw text is logged.
            // The same declared code the outbox monitor read reports for a
            // terminally failed message (OutboxEndpoints), so both surfaces agree.
            state == AssetProcessingState.NeedsIntervention
                ? ErrorCodes.Common.OutboxDeliveryFailed
                : null,
            state == AssetProcessingState.NeedsIntervention
                ? "تعذّر تنفيذ الترحيل المحاسبي. يتطلب هذا الأمر تدخلاً. استخدم معرّف التتبع للاطلاع على التفاصيل."
                : null,
            message.Id.ToString(),
            message.RetryCount);
    }
}

public interface IAssetOperationPostingMessage
{
    Task<AssetOperationRequestResolution> ResolveRequestAsync(int operationId, CancellationToken ct);
    Task<IReadOnlyList<AssetJournalConfirmationResolution>> ResolveConfirmationsAsync(
        int operationId, IReadOnlyCollection<AssetProcessingEffect> requiredEffects, CancellationToken ct);
    Task<AssetOperationProcessingStatus> DeriveStatusAsync(
        int operationId, IReadOnlyCollection<AssetProcessingEffect> requiredEffects, CancellationToken ct);
    Task<Result> ResetFailedMessageAsync(int messageId, CancellationToken ct);
}

/// <summary>Outcome of resolving the single posting request.</summary>
public record AssetOperationRequestResolution(
    bool IsIdle,
    bool IsAmbiguous,
    int MatchCount,
    AssetProcessingStageStatus? Status)
{
    /// <summary>The lowest matching message id, so an ambiguous match still has a trace id.</summary>
    public int? MessageId { get; init; }

    public static AssetOperationRequestResolution Idle { get; } = new(true, false, 0, null);

    public static AssetOperationRequestResolution Found(AssetProcessingStageStatus status) =>
        new(false, false, 1, status) { MessageId = status.OutboxMessageId };

    public static AssetOperationRequestResolution Ambiguous(int count) => new(false, true, count, null);
}

/// <summary>Outcome of resolving one required effect's confirmation.</summary>
public record AssetJournalConfirmationResolution(
    AssetProcessingEffect Effect,
    bool IsMissing,
    bool IsAmbiguous,
    bool IsPayloadMismatch,
    AssetProcessingStageStatus? Status,
    string? ErrorCode,
    string? ErrorMessage)
{
    /// <summary>No journal is committed for the effect yet — idle, not an error.</summary>
    public bool IsNotReached { get; init; }

    /// <summary>The message the resolution refers to, when one exists.</summary>
    public int? MessageId { get; init; }

    public static AssetJournalConfirmationResolution Found(
        AssetProcessingEffect effect, AssetProcessingStageStatus status) =>
        new(effect, false, false, false, status, null, null) { MessageId = status.OutboxMessageId };

    public static AssetJournalConfirmationResolution NotReached(AssetProcessingEffect effect) =>
        new(effect, false, false, false, null, null, null) { IsNotReached = true };

    public static AssetJournalConfirmationResolution Missing(AssetProcessingEffect effect) =>
        new(effect, true, false, false, null,
            ErrorCodes.Assets.OutboxMessageNotFound,
            "رسالة تأكيد القيد المحاسبي مفقودة");

    public static AssetJournalConfirmationResolution Ambiguous(AssetProcessingEffect effect, int count) =>
        new(effect, false, true, false, null,
            ErrorCodes.Assets.OutboxMessageAmbiguous,
            $"توجد {count} رسائل تأكيد لهذه العملية؛ لا يمكن تحديد أيها");

    public static AssetJournalConfirmationResolution PayloadMismatch(AssetProcessingEffect effect) =>
        new(effect, false, false, true, null,
            ErrorCodes.Assets.OutboxMessageNotFound,
            "محتوى رسالة التأكيد لا يطابق القيد المحاسبي");
}
