using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Parties.Entities;
using ERP_Government.Domain.Procurement.Entities;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One recognition line: one asset, one unique line number, exactly one internal
/// source (FR-038, FR-039, data-model §5.2).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RecognizedCost"/> is the single gross amount (FR-044); there is no
/// book-value column, because carrying value is <c>RecognizedCost −
/// AccumulatedDepreciation − AccumulatedImpairment</c> read at a date (FR-045, D14).
/// It stays null until execution, where it is frozen in base currency together with
/// <see cref="ExchangeRate"/> and <see cref="ExchangeRateDate"/> (FR-047).
/// </para>
/// <para>
/// The line carries either the cost path (<see cref="PurchaseCost"/> +
/// <see cref="AdditionalCosts"/>) or the valuation path
/// (<see cref="MeasurementAmount"/>), never both (FR-041). The opening accumulators
/// are non-zero only for an opening registration (FR-046).
/// </para>
/// </remarks>
public class AssetRegistrationLine : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Unique with the operation (FR-038).</summary>
    public int LineNumber { get; set; }

    /// <summary>
    /// One asset per line (FR-038). For a count source naming an unregistered found
    /// item, this is the newly created card (FR-039b).
    /// </summary>
    public int AssetId { get; set; }

    /// <summary>Set only when the header's source is <c>Receipt</c> (FR-039).</summary>
    public int? SourceAssetReceiptLineId { get; set; }

    /// <summary>Set only when the header's source is <c>Count</c> (FR-039).</summary>
    public int? SourceCountLineId { get; set; }

    public AssetAcquisitionType AcquisitionType { get; set; }

    public DateOnly? AcquisitionDate { get; set; }

    public int? SourcePartyId { get; set; }

    /// <summary>The document reference when it differs from the header's.</summary>
    public string? DocumentNumber { get; set; }

    /// <summary>The document currency (data-model §5.2).</summary>
    public int CurrencyId { get; set; }

    public decimal? PurchaseCost { get; set; }

    /// <summary>
    /// سعر الوحدة قبل الكمية (DEP-043). <see cref="PurchaseCost"/> يُحتسب منه:
    /// <c>UnitPrice × Quantity</c>، ولا يُدخل مباشرة.
    /// </summary>
    public decimal? UnitPrice { get; set; }

    /// <summary>الكمية المجمّدة وقت التنفيذ؛ منسوخة من بطاقة الأصل (DEP-043).</summary>
    public int Quantity { get; set; } = 1;

    public decimal AdditionalCosts { get; set; }

    /// <summary>
    /// مبلغ التقييم (DEP-041): first-recognition amount of an asset acquired without
    /// a purchase price (grant, transfer, inherited/opening, self-constructed), from
    /// an approved document, valuation or construction cost. Alternative input path
    /// to <see cref="RecognizedCost"/>, not a revaluation measurement basis (FR-041).
    /// </summary>
    public decimal? MeasurementAmount { get; set; }

    /// <summary>Fixed at execution, never replayed at a different rate later (FR-047).</summary>
    public decimal? ExchangeRate { get; set; }

    public DateOnly? ExchangeRateDate { get; set; }

    public int BaseCurrencyId { get; set; }

    /// <summary>The single gross amount, in base currency; null until execution (FR-044).</summary>
    public decimal? RecognizedCost { get; set; }

    /// <summary>Opening accumulator; non-zero only for an opening registration (FR-046).</summary>
    public decimal AccumulatedDepreciation { get; set; }

    /// <summary>Opening accumulator; non-zero only for an opening registration (FR-046).</summary>
    public decimal AccumulatedImpairment { get; set; }

    public decimal? ResidualValueBaseAmount { get; set; }

    public DateOnly? AvailableForUseDate { get; set; }

    public string? Notes { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public AssetRegistration? AssetRegistration { get; set; }
    public Asset? Asset { get; set; }
    public AssetReceiptLine? SourceAssetReceiptLine { get; set; }
    public AssetCountLine? SourceCountLine { get; set; }
    public Currency? Currency { get; set; }
    public Currency? BaseCurrency { get; set; }
    public Party? SourceParty { get; set; }
}
