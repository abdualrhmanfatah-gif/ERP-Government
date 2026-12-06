using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Disposals.Common;

/// <summary>
/// One asset to dispose of, as the accountant expresses it. The proceeds, the
/// rate, and the cost travel with the document; the snapshot itself is taken by
/// the executor, never by the caller (FR-058).
/// </summary>
/// <param name="AssetId">The whole asset being disposed of (FR-057).</param>
/// <param name="DisposalMethod">Sale, write-off, loss, or donation.</param>
/// <param name="SaleProceeds">In the sale currency; null when there is none.</param>
/// <param name="SaleCurrencyId">Required once there are proceeds (FR-060).</param>
/// <param name="ExchangeRateToBase">The fixed document rate (FR-060).</param>
/// <param name="DisposalCostBase">Base-currency cost of the disposal; non-negative.</param>
/// <param name="RecipientPartyId">Who the asset went to, when there is one.</param>
/// <param name="ExclusionDocumentReference">Supporting document for the exclusion.</param>
/// <param name="Notes">Free text carried onto the line.</param>
public record DisposalLineInput(
    int AssetId,
    AssetDisposalMethod DisposalMethod,
    decimal? SaleProceeds = null,
    int? SaleCurrencyId = null,
    decimal? ExchangeRateToBase = null,
    decimal DisposalCostBase = 0m,
    int? RecipientPartyId = null,
    string? ExclusionDocumentReference = null,
    string? Notes = null);
