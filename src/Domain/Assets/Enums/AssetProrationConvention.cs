namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// قاعدة توزيع الإهلاك على الزمن أو على الاستهلاك الفعلي (FR-007).
/// </summary>
public enum AssetProrationConvention
{
    None = 0,
    Daily = 1,
    Monthly = 2,
    Yearly = 3
}
