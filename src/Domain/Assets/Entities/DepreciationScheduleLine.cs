using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

public class DepreciationScheduleLine : BaseAuditableEntity
{
    public int DepreciationRunId { get; set; }
    public int AssetId { get; set; }
    public int FiscalYearId { get; set; }
    public int FiscalPeriodId { get; set; }
    public DateOnly DepreciationDate { get; set; }
    public string Method { get; set; } = string.Empty;
    public decimal OpeningAccumulatedDepreciation { get; set; }
    public decimal Amount { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public AssetDepreciationRun? DepreciationRun { get; set; }
    public Asset? Asset { get; set; }
}
