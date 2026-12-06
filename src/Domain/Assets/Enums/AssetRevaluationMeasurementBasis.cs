namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// أساس قياس القيمة المعاد تقويمها؛ سياسة قابلة للتهيئة على مستوى الوحدة.
/// </summary>
public enum AssetRevaluationMeasurementBasis
{
    FairValue = 0,
    ReplacementCost = 1,
    RecoverableAmount = 2,
    RealisableValue = 3
}
