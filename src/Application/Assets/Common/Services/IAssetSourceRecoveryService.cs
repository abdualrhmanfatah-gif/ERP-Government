namespace ERP_Government.Application.Assets.Common.Services;

public interface IAssetSourceRecoveryService
{
    /// <summary>
    /// Re-drives a failed asset operation's posting by returning its outbox
    /// message to <c>Pending</c> (T043, FR-014b). It never recreates a journal
    /// entry: <c>CreateSystemJournalEntryCommand</c> is idempotent on
    /// <c>(SourceType, SourceId, SourceAttempt, SourceOperation)</c>, so a re-drive
    /// that finds the entry already committed is a no-op, not a duplicate.
    /// </summary>
    Task<RecoveryResult> RetrySourceAsync(
        string sourceType,
        int sourceId,
        int sourceAttempt,
        string sourceOperation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists asset operations whose posting is queued, in flight, or failed, with
    /// the processing indicator derived from the outbox (T042, research D15).
    /// </summary>
    Task<List<PendingSourceInfo>> GetPendingSourcesAsync(
        CancellationToken cancellationToken = default);
}

public record RecoveryResult(bool Success, string? FailureReason = null, long? JournalEntryId = null);

public record PendingSourceInfo
{
    public string SourceType { get; init; } = string.Empty;
    public int SourceId { get; init; }
    public int SourceAttempt { get; init; }
    public string SourceOperation { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;

    /// <summary>One of Queued, Retrying, InFlight, or Failed (research D15 mapping).</summary>
    public string ProcessingState { get; init; } = string.Empty;

    public DateTimeOffset? LastAttemptAt { get; init; }
    public DateTimeOffset? NextRetryAt { get; init; }
    public int RetryCount { get; init; }
    public string? ErrorMessage { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
