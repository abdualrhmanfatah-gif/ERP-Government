using System.Text.Json;
using ERP_Government.Domain.Common;

namespace ERP_Government.Application.Assets.Common.Services;

/// <summary>
/// Re-drives asset-operation posting through the outbox (T028, T042, T043).
/// </summary>
/// <remarks>
/// The legacy version drove <c>AssetTransactions</c> and
/// <c>AssetOpeningBalanceBatches</c> directly, which meant the retry state lived
/// in a column the ledger effect had to be kept in step with by hand. Under the
/// unified model there is exactly one posting message per effect, its attempt and
/// lease live on the outbox row, and the operation is found by the idempotency
/// tuple <c>(SourceType, SourceId, SourceAttempt, SourceOperation)</c> rather than
/// by aggregate id — research D14/D15/D16.
/// </remarks>
public class AssetSourceRecoveryService(
    IApplicationDbContext context) : IAssetSourceRecoveryService
{
    private const string SourceType = "AssetOperation";

    /// <summary>
    /// The posting <em>request</em> message for an asset operation, not the
    /// <c>JournalEntryPosted</c> confirmation. Re-driving a confirmation cannot
    /// recreate a journal entry, so matching confirmations here would report a
    /// stuck operation as re-drivable while leaving its ledger effect missing.
    /// The concrete type name is enqueued by <c>ExecuteOperation</c> and resolved
    /// by <c>AssetOperationPostingMessage</c> (T040); this fragment is the seam
    /// that resolver owns.
    /// </summary>
    private const string MessageTypeFragment = "AssetOperationPostingRequest";

    public async Task<RecoveryResult> RetrySourceAsync(
        string sourceType,
        int sourceId,
        int sourceAttempt,
        string sourceOperation,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(sourceType, SourceType, StringComparison.OrdinalIgnoreCase))
            return new RecoveryResult(false, $"Unknown source type: {sourceType}");

        var candidates = await context.OutboxMessages
            .Where(m => m.TypeName.Contains(MessageTypeFragment))
            .ToListAsync(cancellationToken);

        var match = candidates
            .Select(m => new { Message = m, Key = ReadKey(m) })
            .Where(x => x.Key is not null
                && string.Equals(x.Key.SourceType, SourceType, StringComparison.OrdinalIgnoreCase)
                && x.Key.SourceId == sourceId
                && string.Equals(x.Key.SourceOperation, sourceOperation, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (match.Count == 0)
            return new RecoveryResult(false, "No posting message exists for this operation.");

        // A newer attempt has superseded the one the caller is holding: re-driving
        // the stale one would resurrect an abandoned effect.
        if (match.All(x => x.Key!.SourceAttempt > sourceAttempt))
            return new RecoveryResult(false, "Source attempt mismatch. A newer attempt exists.");

        var message = match.OrderByDescending(x => x.Key!.SourceAttempt).First().Message;

        if (message.Status == OutboxMessageStatus.Processed)
        {
            // The effect is already committed. CreateSystemJournalEntryCommand is
            // idempotent on this tuple, so re-driving is unnecessary, not harmful.
            return new RecoveryResult(
                true,
                "Journal entry already committed. No re-drive needed.",
                long.TryParse(message.AggregateId, out var committedId) ? committedId : null);
        }

        message.Status = OutboxMessageStatus.Pending;
        message.LeaseExpiry = null;
        message.NextRetryAt = null;
        message.ErrorMessage = null;

        // LastAttemptAt is deliberately left in place: research D15 keeps it
        // populated so the operator can still see when the last attempt ran.
        await context.SaveChangesAsync(cancellationToken);

        return new RecoveryResult(true, "Source reset for retry. Posting will be retried.");
    }

    public async Task<List<PendingSourceInfo>> GetPendingSourcesAsync(
        CancellationToken cancellationToken = default)
    {
        var messages = await context.OutboxMessages
            .Where(m => m.TypeName.Contains(MessageTypeFragment)
                && (m.Status == OutboxMessageStatus.Pending
                    || m.Status == OutboxMessageStatus.Processing
                    || m.Status == OutboxMessageStatus.Failed))
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(cancellationToken);

        var results = new List<PendingSourceInfo>();

        foreach (var message in messages)
        {
            var key = ReadKey(message);
            if (key is null
                || !string.Equals(key.SourceType, SourceType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            results.Add(new PendingSourceInfo
            {
                SourceType = key.SourceType,
                SourceId = key.SourceId,
                SourceAttempt = key.SourceAttempt,
                SourceOperation = key.SourceOperation,
                Status = message.Status.ToString(),
                ProcessingState = ResolveProcessingState(message),
                LastAttemptAt = message.LastAttemptAt,
                NextRetryAt = message.NextRetryAt,
                RetryCount = message.RetryCount,
                ErrorMessage = message.ErrorMessage,
                CreatedAt = message.CreatedAt
            });
        }

        return results;
    }

    /// <summary>Indicator mapping from research D15.</summary>
    private static string ResolveProcessingState(OutboxMessage message) => message.Status switch
    {
        OutboxMessageStatus.Pending when message.LastAttemptAt is null => "Queued",
        OutboxMessageStatus.Pending => "Retrying",
        OutboxMessageStatus.Processing => "InFlight",
        OutboxMessageStatus.Failed => "Failed",
        _ => message.Status.ToString()
    };

    private static PostingKey? ReadKey(OutboxMessage message)
    {
        try
        {
            using var document = JsonDocument.Parse(message.Payload);
            var root = document.RootElement;

            return new PostingKey(
                ReadString(root, "sourceType"),
                ReadInt(root, "sourceId"),
                ReadInt(root, "sourceAttempt"),
                ReadString(root, "sourceOperation"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static int ReadInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.TryGetInt32(out var parsed)
            ? parsed
            : 0;

    private sealed record PostingKey(string SourceType, int SourceId, int SourceAttempt, string SourceOperation);
}
