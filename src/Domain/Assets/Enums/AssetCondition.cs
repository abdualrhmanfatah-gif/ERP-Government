namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// الحالة الفنية للأصل كما تُسجَّل وقت الجرد أو الاستلام.
/// </summary>
public enum AssetCondition
{
    Serviceable = 0,
    NeedsRepair = 1,
    OutOfService = 2,
    Defective = 3
}
