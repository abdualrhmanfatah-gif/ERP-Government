namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// حالة الأصل المادية. الإتلاف والشطب ليسا حالة أصل بل ناتج عملية استبعاد.
/// </summary>
public enum AssetAssetStatus
{
    Draft = 0,
    Registered = 1,
    Active = 2,
    UnderMaintenance = 3
}
