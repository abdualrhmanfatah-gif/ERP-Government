namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// نتيجة الفحص الفني لسلعة مستلمة قبل تسجيلها.
/// </summary>
public enum AssetInspectionStatus
{
    PendingInspection = 0,
    Accepted = 1,
    Rejected = 2
}
