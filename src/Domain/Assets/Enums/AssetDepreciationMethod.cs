namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// طريقة الاحهلاك؛ تُعرَّف على مستوى مجموعة الأصول كقيمة افتراضية ترثها الأصول.
/// </summary>
public enum AssetDepreciationMethod
{
    StraightLine = 0,
    DecliningBalance = 1,
    UnitsOfProduction = 2
}
