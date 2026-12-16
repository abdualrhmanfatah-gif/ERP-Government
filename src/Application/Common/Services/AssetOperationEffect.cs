using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Common.Services;

/// <summary>
/// One operation's frozen operands for the carrying-value projection of
/// <c>data-model.md</c> §18. Produced by <see cref="AssetValuationService"/>'s
/// effect loader, summed by its projection, and never persisted or summed
/// anywhere else (FR-005, FR-045, research D8/D14).
/// </summary>
/// <remarks>
/// A reversal row (<see cref="ReversalOfOperationId"/> set) carries no operands
/// of its own: the projection subtracts its original's frozen effect, exactly
/// once, effective-dated by the reversal's own <see cref="OperationDate"/>
/// (research D21). Disposal rows carry only <see cref="BookValueAtDisposal"/> —
/// proceeds, disposal costs, and the gain/loss result are deliberately absent so
/// they can never be deducted a second time (FR-045, FR-059).
/// </remarks>
public sealed record AssetOperationEffect
{
    public required int AssetId { get; init; }

    public required int OperationId { get; init; }

    public required AssetOperationType OperationType { get; init; }

    public required AssetOperationStatus Status { get; init; }

    public required DateOnly OperationDate { get; init; }

    public int? ReversalOfOperationId { get; init; }

    /// <summary>The single gross amount at recognition, base currency (FR-044).</summary>
    public decimal RecognizedCost { get; init; }

    /// <summary>Opening accumulator carried into an opening registration (FR-043).</summary>
    public decimal OpeningAccumulatedDepreciation { get; init; }

    /// <summary>Opening accumulator carried into an opening registration (FR-043).</summary>
    public decimal OpeningAccumulatedImpairment { get; init; }

    public AssetRegistrationSource? RegistrationSource { get; init; }

    public int? BaseCurrencyId { get; init; }

    /// <summary>The approved depreciation fact of the line, always positive (FR-078).</summary>
    public decimal DepreciationAmount { get; init; }

    /// <summary>The impairment line amount; its direction comes from the action (FR-072).</summary>
    public decimal ImpairmentAmount { get; init; }

    public AssetImpairmentAction ImpairmentAction { get; init; }

    /// <summary>Already signed: <c>NewBookValue − OldBookValue</c> (FR-067).</summary>
    public decimal RevaluationAmount { get; init; }

    /// <summary>The frozen snapshot after accruing depreciation to the disposal date (FR-058).</summary>
    public decimal BookValueAtDisposal { get; init; }

    /// <summary>المبلغ الأساسي المجمّد لإضافة التكلفة؛ يرفع التكلفة الكلية (DEP-043).</summary>
    public decimal CostAdditionAmount { get; init; }
}
