using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One row per relationship between an <see cref="AssetOperation"/> and a journal
/// entry, in either of exactly two shapes (FR-091, FR-092, FR-093).
/// </summary>
/// <remarks>
/// <para>
/// A <em>produced</em> entry (<see cref="AssetJournalLinkPurpose.ProducedEntry"/>)
/// is one this feature created: the operation's ledger effect. It carries no
/// allocation detail.
/// </para>
/// <para>
/// An <em>allocation</em> (<see cref="AssetJournalLinkPurpose.Allocation"/>)
/// distributes an <em>already posted</em> journal line across assets. It carries
/// the allocated line, the registration line it lands on, the role that line plays
/// on the asset, and a positive base-currency amount.
/// </para>
/// <para>
/// The shape is enforced by one <c>OR</c>-joined check constraint,
/// <c>CK_AssetOperationJournalEntries_LinkShape</c>, so the database rejects
/// incomplete or mixed rows independently of the handler. Two separate
/// single-shape constraints would be unsatisfiable — no row of either shape would
/// pass both — so the shape is expressed as exactly one constraint with two
/// admitted branches (data-model §12.1).
/// </para>
/// <para>
/// <c>JournalEntryLineId</c> is the module's only <c>long</c> reference, because
/// <c>JournalEntryLine.Id</c> is a <c>long</c> (FR-018a, research D18). Every other
/// key here is <c>int</c>.
/// </para>
/// </remarks>
public class AssetOperationJournalEntry : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    public int JournalEntryId { get; set; }

    public AssetJournalLinkPurpose LinkPurpose { get; set; }

    /// <summary>Which financial effect this link represents (FR-092).</summary>
    public AssetJournalEntryType JournalEntryType { get; set; }

    /// <summary>Allocations only: the distributed journal line.</summary>
    public long? JournalEntryLineId { get; set; }

    /// <summary>Allocations only: the recognition line the amount lands on.</summary>
    public int? AssetRegistrationLineId { get; set; }

    /// <summary>Allocations only: which accumulator of the asset this amount is.</summary>
    public AssetAllocationRole? AllocationRole { get; set; }

    /// <summary>Allocations only: positive, in base currency (FR-094, FR-096).</summary>
    public decimal? AllocatedBaseAmount { get; set; }

    public AssetOperation? AssetOperation { get; set; }
}