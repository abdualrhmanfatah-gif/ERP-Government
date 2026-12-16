namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// نوع القيد المُنتَج عن العملية؛ يُستخدم في مطابقة رسالة التأكيد (FR-014a).
/// </summary>
public enum AssetJournalEntryType
{
    Recognition = 0,
    Depreciation = 1,
    Disposal = 2,
    Revaluation = 3,
    Impairment = 4,
    Reversal = 5,

    /// <summary>قيد إضافة تكلفة إلى أصل (DEP-043).</summary>
    CostAddition = 6
}
