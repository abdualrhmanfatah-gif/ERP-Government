namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// نوع العملية المطبَّقة على الأصل. السجل المركزي <c>AssetOperation</c> يحمل هذا النوع،
/// ويوجد نوع واحد متخصص (رأس) لكل قيمة عدا <see cref="Receipt"/>.
/// </summary>
public enum AssetOperationType
{
    Receipt = 1,
    Registration = 2,
    Transfer = 3,
    Disposal = 4,
    Revaluation = 5,
    Impairment = 6,
    Depreciation = 7,
    Count = 8,

    /// <summary>إضافة تكلفة إلى أصل واحد (DEP-043).</summary>
    CostAddition = 9
}
