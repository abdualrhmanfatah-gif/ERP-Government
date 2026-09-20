using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.FinancialSettings.Entities;

public class AssetOpeningSettings : BaseAuditableEntity
{
    public int OpeningBalancesEquityAccountId { get; set; }
    public bool IsActive { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];

    public Account? OpeningBalancesEquityAccount { get; set; }
}
