using ERP_Government.Domain.Common;
using ERP_Government.Domain.Accounting.Entities;

namespace ERP_Government.Domain.Budgeting.Entities;

public class Fund : BaseAuditableEntity<int>
{
    public string FundNumber { get; set; } = string.Empty;
    public string FundName { get; set; } = string.Empty;
    public Enums.FundType FundType { get; set; }
    public Enums.FundCategory FundCategory { get; set; }
    public string? Description { get; set; }
    public int FundAccountId { get; set; }
    public int? CurrencyId { get; set; }
    public bool IsActive { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];

    public Account FundAccount { get; set; } = null!;
}
