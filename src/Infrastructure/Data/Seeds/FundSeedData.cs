using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;

namespace ERP_Government.Infrastructure.Data.Seeds;

/// <summary>
/// Fund seed data — 2 funds (General Operating, Capital Development).
/// </summary>
public static class FundSeedData
{
    public static List<Fund> GetFunds(int fundAccountId) =>
    [
        new()
        {
            FundNumber = "F001",
            FundName = "General Operating Fund",
            FundType = FundType.General,
            FundCategory = FundCategory.Operating,
            FundAccountId = fundAccountId,
            IsActive = true
        }
    ];
}
