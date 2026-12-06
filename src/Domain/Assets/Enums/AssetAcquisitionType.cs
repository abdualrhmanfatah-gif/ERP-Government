namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// أنواع الاقتناء — used in AssetRecognitionDetail and AssetOpeningBalanceDetail.
/// </summary>
public enum AssetAcquisitionType
{
    Purchase = 0,
    Grant = 1,
    Transfer = 2,
    Donation = 3,
    Inherited = 4,
    SelfConstructed = 5
}
