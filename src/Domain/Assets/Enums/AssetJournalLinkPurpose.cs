namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// غرض الربط بين العملية وقيد اليومية: إما القيد المُنتَج أو حصة التوزيع.
/// </summary>
public enum AssetJournalLinkPurpose
{
    ProducedEntry = 0,
    Allocation = 1
}
