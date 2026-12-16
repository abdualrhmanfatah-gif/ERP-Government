using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Common;

namespace ERP_Government.Domain.Events.Assets;

/// <summary>
/// Raised on an <c>Approved</c> asset operation that has a ledger effect, asking the
/// accounting integration to produce the entry (FR-014a, FR-014h).
/// </summary>
/// <remarks>
/// <para>
/// The event carries the effect, the operation's ledger source tuple, and the lines of
/// the entry to produce, rather than a pre-built entry: the amounts live in the
/// story-specific line tables, so the executing use case reads them and hands them
/// over here, and the entry itself is written inside the handler's transaction
/// (FR-014g).
/// </para>
/// <para>
/// It is raised <em>while the operation is still Approved</em>. Completion happens
/// only after the corresponding <c>JournalEntryPosted</c> confirms the entry and every
/// required effect of the same operation is confirmed — never here (FR-014a).
/// </para>
/// <para>
/// A request raised without lines has no entry to write and is rejected by the
/// handler rather than turned into an empty entry (FR-014h).
/// </para>
/// </remarks>
public class AssetOperationPostingRequested : BaseEvent, IHasSourceEntity
{
    public int SourceEntityId { get; init; }
    public string SourceEntityType => "AssetOperation";
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;

    public int AssetOperationId { get; init; }

    public AssetJournalEntryType Effect { get; init; }

    /// <summary>Stable across retries; part of the ledger source tuple (research D16).</summary>
    public int SourceAttempt { get; init; }

    /// <summary><c>Create</c> or <c>Reverse</c> — the only two values the ledger accepts.</summary>
    public string SourceOperation { get; init; } = "Create";

    public int? FiscalPeriodId { get; init; }

    public DateOnly OperationDate { get; init; }

    /// <summary>The lines of the entry this request asks the ledger to produce.</summary>
    public IReadOnlyList<AssetOperationEntryLine> Lines { get; init; } = [];

    /// <summary>Copied onto the produced entry when the caller supplies one.</summary>
    public string? Narration { get; init; }
}

/// <summary>
/// One line of the entry a posting request asks for, mirroring the shape the system
/// entry command accepts so the handler copies it across without inventing values.
/// </summary>
public sealed record AssetOperationEntryLine
{
    public int AccountId { get; init; }

    public int CurrencyId { get; init; }

    public decimal ExchangeRate { get; init; } = 1;

    public decimal Debit { get; init; }

    public decimal Credit { get; init; }

    public string? Description { get; init; }

    public int? CostCenterId { get; init; }
}

/// <summary>
/// The ledger source of an asset operation is always the same string, so the
/// per-effect attempt number and the two allowed source operations are declared once
/// here rather than at each call site (research D16).
/// </summary>
public static class AssetOperationLedgerSource
{
    public const string SourceType = "AssetOperation";
    public const string Create = "Create";
    public const string Reverse = "Reverse";

    /// <summary>
    /// The fixed attempt number per required financial effect. The ledger source tuple
    /// is <c>(AssetOperation, operationId, attempt, Create|Reverse)</c> and must stay
    /// stable across retries, so the effect → attempt mapping is part of the contract
    /// rather than something chosen at runtime (research D16, data-model §17.2).
    /// </summary>
    public static int AttemptFor(AssetJournalEntryType effect) => effect switch
    {
        AssetJournalEntryType.Recognition => 1,
        AssetJournalEntryType.Depreciation => 2,
        AssetJournalEntryType.Disposal => 3,
        AssetJournalEntryType.Revaluation => 4,
        AssetJournalEntryType.Impairment => 5,
        AssetJournalEntryType.Reversal => 6,
        AssetJournalEntryType.CostAddition => 7,
        _ => throw new ArgumentOutOfRangeException(nameof(effect), effect, "Unknown financial effect.")
    };
}