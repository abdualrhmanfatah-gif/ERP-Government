using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Security.Entities;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The single central record every asset operation shares (FR-011…FR-013).
/// </summary>
/// <remarks>
/// Deliberately carries <em>no</em> <c>AssetId</c> (assets exist only in lines,
/// FR-016), <em>no</em> <c>JournalEntryId</c> (links live in
/// <c>AssetOperationJournalEntries</c>, FR-091), <em>no</em> posting-status column,
/// and <em>no</em> cancellation-guard flag — the guard reads the outbox instead,
/// because a stored duplicate could disagree with it (FR-013c, research D14).
/// </remarks>
public class AssetOperation : BaseAuditableEntity<int>
{
    public string OperationNumber { get; set; } = string.Empty;
    public AssetOperationType OperationType { get; set; }
    public DateOnly OperationDate { get; set; }
    public AssetOperationStatus Status { get; set; } = AssetOperationStatus.Draft;

    /// <summary>Mandatory once a financial effect is fixed (FR-017); the year is derived from the period.</summary>
    public int? FiscalPeriodId { get; set; }

    /// <summary>The operation that caused this one, e.g. the count behind a settlement (FR-019).</summary>
    public int? SourceOperationId { get; set; }

    /// <summary>At most one reversal per original (FR-019, FR-022a).</summary>
    public int? ReversalOfOperationId { get; set; }

    /// <summary>Mandatory for correction, reversal, and cancellation (FR-014).</summary>
    public string? Reason { get; set; }

    public string? Notes { get; set; }

    public int? ApprovedById { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public int? ExecutedById { get; set; }
    public DateTimeOffset? ExecutedAt { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public FiscalPeriod? FiscalPeriod { get; set; }
    public AssetOperation? SourceOperation { get; set; }
    public AssetOperation? ReversalOfOperation { get; set; }
    public User? ApprovedBy { get; set; }
    public User? ExecutedBy { get; set; }

    /// <summary>
    /// Whether this type moves money. A transfer or a count changes custody or
    /// observation only, so it completes on execution; every other type stays
    /// <c>Approved</c> until its ledger effect is confirmed (FR-014a).
    /// </summary>
    public bool HasLedgerEffect() => OperationType switch
    {
        AssetOperationType.Transfer => false,
        AssetOperationType.Count => false,
        AssetOperationType.Receipt => false,
        _ => true
    };

    /// <summary>
    /// The single required ledger effect of this operation, used both to raise the
    /// posting request and to resolve its confirmation (FR-014a).
    /// </summary>
    public AssetJournalEntryType RequiredEffect() => OperationType switch
    {
        AssetOperationType.Registration => AssetJournalEntryType.Recognition,
        AssetOperationType.Disposal => AssetJournalEntryType.Disposal,
        AssetOperationType.Revaluation => AssetJournalEntryType.Revaluation,
        AssetOperationType.Impairment => AssetJournalEntryType.Impairment,
        AssetOperationType.Depreciation => AssetJournalEntryType.Depreciation,
        AssetOperationType.CostAddition => AssetJournalEntryType.CostAddition,
        _ => AssetJournalEntryType.Recognition
    };

    /// <summary>
    /// Raises the posting request while leaving the status at <c>Approved</c>. The
    /// status is deliberately <em>not</em> advanced here: completion belongs to the
    /// confirmation handler, once every required effect is confirmed (FR-014a,
    /// FR-014h).
    /// </summary>
    /// <param name="lines">
    /// The lines of the entry to produce, read by the executing use case from its own
    /// line table; the ledger handler writes them as the operation's effect.
    /// </param>
    /// <param name="narration">Optional narration carried onto the produced entry.</param>
    public void RequestPostingAttempt(
        IReadOnlyList<AssetOperationEntryLine> lines,
        string? narration = null)
    {
        if (Status != AssetOperationStatus.Approved)
            throw new InvalidOperationException(
                $"Cannot request a posting attempt in state {Status}. Only an approved operation posts.");

        var effect = RequiredEffect();

        AddDomainEvent(new AssetOperationPostingRequested
        {
            SourceEntityId = Id,
            AssetOperationId = Id,
            Effect = effect,
            SourceAttempt = AssetOperationLedgerSource.AttemptFor(effect),
            SourceOperation = ReversalOfOperationId.HasValue
                ? AssetOperationLedgerSource.Reverse
                : AssetOperationLedgerSource.Create,
            FiscalPeriodId = FiscalPeriodId,
            OperationDate = OperationDate,
            Lines = lines,
            Narration = narration
        });
    }

    /// <summary>
    /// The shared execute path knows only that the operation has lines, not what they
    /// add up to — the amounts belong to each story's own line table — so it raises the
    /// request without them. The ledger handler refuses such a request rather than
    /// producing an empty entry (FR-014h).
    /// </summary>
    public void RequestPostingAttempt() => RequestPostingAttempt([]);
}
