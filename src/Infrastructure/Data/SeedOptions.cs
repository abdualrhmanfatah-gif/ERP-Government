namespace ERP_Government.Infrastructure.Data;

public class SeedOptions
{
    /// <summary>زرع قيد الأرصدة الافتتاحية (OB-2026). معطّل افتراضيًا.</summary>
    public bool OpeningBalances { get; set; } = false;
}
