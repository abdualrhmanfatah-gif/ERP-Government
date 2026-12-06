namespace ERP_Government.Application.Assets.Common.Services;

public interface IInitialSourceGuardService
{
    /// <summary>
    /// Guards the initial source of an asset. Under the unified model the only
    /// source type is <c>AssetOperation</c>, and the guard is keyed by the
    /// idempotency tuple <c>(SourceType, SourceId, SourceAttempt,
    /// SourceOperation)</c> — never by aggregate id, which is shared with other
    /// modules' events (research D16).
    /// </summary>
    Task<SourceGuardResult> GuardInitialSourceAsync(
        int assetId,
        string sourceType,
        int sourceId,
        int sourceAttempt,
        string sourceOperation,
        CancellationToken cancellationToken = default);
}

public record SourceGuardResult(bool IsAllowed, string? FailureReason = null);
