using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One asset's disposal snapshot and outcome (data-model §7.2). The four
/// snapshot columns freeze the carrying amount at the disposal date after
/// depreciation has been accrued to it (FR-058). <see cref="NetProceedsBase"/>
/// and <see cref="GainOrLoss"/> are the only signed money columns on the table
/// (FR-103): every other amount is a non-negative stock.
/// </summary>
/// <remarks>
/// <see cref="GainOrLoss"/> is always <c>SaleProceedsBase − DisposalCostBase −
/// BookValueAtDisposal</c> — the disposal cost is deducted exactly once, from
/// the proceeds, and never fed back through <see cref="NetProceedsBase"/>
/// (FR-059, FR-060a).
/// </remarks>
public class AssetDisposalLine : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Unique with the operation.</summary>
    public int LineNumber { get; set; }

    public int AssetId { get; set; }

    public AssetDisposalMethod DisposalMethod { get; set; }

    /// <summary>Snapshot: gross carrying amount leaving the balance (FR-061).</summary>
    public decimal GrossAmountAtDisposal { get; set; }

    /// <summary>Snapshot: accumulated depreciation leaving the balance (FR-061).</summary>
    public decimal AccumulatedDepreciationAtDisposal { get; set; }

    /// <summary>Snapshot: accumulated impairment leaving the balance (FR-061).</summary>
    public decimal AccumulatedImpairmentAtDisposal { get; set; }

    /// <summary>Snapshot: gross less both accumulators, after accruing depreciation (FR-058).</summary>
    public decimal BookValueAtDisposal { get; set; }

    public int? RecipientPartyId { get; set; }

    public int? SaleCurrencyId { get; set; }

    /// <summary>The proceeds in the sale currency; null when there are none.</summary>
    public decimal? SaleProceeds { get; set; }

    /// <summary>The document rate, fixed at execution.</summary>
    public decimal? ExchangeRateToBase { get; set; }

    /// <summary>Base-currency proceeds; an explicit <c>0</c> when there are none (FR-060).</summary>
    public decimal SaleProceedsBase { get; set; }

    /// <summary>Base-currency disposal cost; non-negative.</summary>
    public decimal DisposalCostBase { get; set; }

    /// <summary>Signed derived value = <c>SaleProceedsBase − DisposalCostBase</c>; may be negative (FR-060b).</summary>
    public decimal NetProceedsBase { get; set; }

    /// <summary>Signed result = <c>SaleProceedsBase − DisposalCostBase − BookValueAtDisposal</c> (FR-059).</summary>
    public decimal GainOrLoss { get; set; }

    public string? ExclusionDocumentReference { get; set; }

    public string? Notes { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public AssetDisposal? AssetDisposal { get; set; }

    public Asset? Asset { get; set; }
}
