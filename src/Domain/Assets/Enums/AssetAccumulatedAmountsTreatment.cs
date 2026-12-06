namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// سياسة التعامل مع مجمعات الإهلاك ومجمعات التدنيع عند إعادة التقويم؛ قابلة للتهيئة.
/// </summary>
public enum AssetAccumulatedAmountsTreatment
{
    RestateGross = 0,
    RestateNet = 1,
    TransferAccumulated = 2
}
