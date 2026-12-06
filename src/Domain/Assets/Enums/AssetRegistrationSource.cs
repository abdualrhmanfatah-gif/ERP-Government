namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// مصدر تسجيل الأصل: كل وحدة تشغيل تربط أصلها بمصدرها (FR-111).
/// </summary>
public enum AssetRegistrationSource
{
    Receipt = 1,
    OpeningBalance = 2,
    Count = 3,
    Direct = 4
}
