namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// حالة دورة حياة العملية. جميع العمليات تشترك في دورة واحدة؛
/// <see cref="Reversed"/> حالة طرفية تعكس أصلاً مكتملاً بأثر رجعي.
/// </summary>
public enum AssetOperationStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2,
    Completed = 3,
    Cancelled = 4,
    Reversed = 5
}
