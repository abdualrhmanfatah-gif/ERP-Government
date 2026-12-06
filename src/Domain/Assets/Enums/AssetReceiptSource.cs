namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// مصدر الاستلام — كيف وصلت الوحدات إلى المستودع (data-model §4.1).
/// <c>InventoryIssue</c> يعني أن وحدة قد سُحبت من مخزون مصنَّف، و
/// <c>DirectAcquisition</c> يعني أنها وصلت بالاكتساب المباشر من مورّد.
/// </summary>
public enum AssetReceiptSource
{
    InventoryIssue = 1,
    DirectAcquisition = 2
}
