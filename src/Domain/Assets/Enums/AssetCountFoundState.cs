namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// نتيجة فحص الأصل أثناء الجرد مقارنةً بلقطة النظام.
/// </summary>
public enum AssetCountFoundState
{
    NotExamined = 0,
    Found = 1,
    NotFound = 2,
    Unverifiable = 3
}
