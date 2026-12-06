using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The registration header (FR-037, data-model §5.1). Its primary key <em>is</em>
/// the <see cref="AssetOperation"/> id, so the header and the operation are one
/// record rather than two that can drift apart.
/// </summary>
/// <remarks>
/// The header fixes how the document is recognised and how it meets the ledger:
/// which of the four sources it draws from, whether it produces its own entry or
/// attaches to one that already exists (FR-050), the supporting document reference
/// a direct registration must justify itself with (FR-049), and the counter account
/// an entry-producing registration credits.
/// </remarks>
public class AssetRegistration : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    public AssetRegistrationSource SourceType { get; set; }

    public AccountingMode AccountingMode { get; set; }

    /// <summary>Mandatory when <see cref="SourceType"/> is <c>Direct</c> (FR-049).</summary>
    public string? DocumentNumber { get; set; }

    /// <summary>Required when <see cref="AccountingMode"/> is <c>CreateEntry</c>.</summary>
    public int? CounterAccountId { get; set; }

    public AssetOperation? AssetOperation { get; set; }
    public Account? CounterAccount { get; set; }
}
