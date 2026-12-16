using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Domain.Common;

/// <summary>
/// A point-in-time carrying amount, derived for reading only — never persisted
/// (FR-005, FR-045, research D14/D21). The arithmetic lives in
/// <c>AssetValuationService</c> and nowhere else.
/// </summary>
/// <param name="RegistrationSource">
/// The source the recognised registration came from — the member that replaces
/// the deleted <c>InitialEntryMode</c> on the record (research D8).
/// </param>
public record AssetValuation(
    bool HasRecognizedSource,
    AssetRegistrationSource? RegistrationSource,
    DateOnly? InitialRecognitionDate,
    int? BaseCurrencyId,
    decimal GrossRegistrationAmount,
    decimal NetCostAddition,
    decimal NetRevaluation,
    decimal AccumulatedDepreciation,
    decimal AccumulatedImpairment,
    decimal CurrentValue,
    DateOnly? LastDepreciationDate,
    bool IsFullyDepreciated,
    bool HasPendingPosting);
