namespace ERP_Government.Domain.Assets.Enums;

/// <summary>
/// دور حصيلة التوزيع المرتبط بقيد مُنتَج؛ يستبدل <c>AllocationRole</c> القديم.
/// </summary>
public enum AssetAllocationRole
{
    AssetGross = 0,
    AccumulatedDepreciation = 1,
    AccumulatedImpairment = 2
}
