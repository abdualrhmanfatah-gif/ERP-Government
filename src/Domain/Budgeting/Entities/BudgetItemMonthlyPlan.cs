using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Budgeting.Entities;

public class BudgetItemMonthlyPlan : BaseAuditableEntity<int>
{
    public int BudgetItemId { get; set; }
    public int FiscalPeriodId { get; set; }
    public decimal PlannedAmount { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public BudgetItem BudgetItem { get; set; } = null!;
}
