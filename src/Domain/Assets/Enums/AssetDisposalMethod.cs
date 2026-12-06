namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// طريقة استبعاد الأصل: بيع، أو شطب، أو فقد، أو تبرع.
/// </summary>
public enum AssetDisposalMethod
{
    Sale = 0,
    WriteOff = 1,
    Loss = 2,
    Donation = 3
}
