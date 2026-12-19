using ERP_Government.Infrastructure.Data.Seeds;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets;

/// <summary>
/// M2/M16 — كل حسابات خريطة مجموعات الأصول (الأصل + مخصص الإهلاك + مصروف الإهلاك +
/// حساب التصفية) يجب أن تكون موجودة في الدليل المعتمد وقابلة للقيد، وإلا فشل
/// PostDepreciationCommand عند الترحيل («مجموعة الأصول ... ليست مرتبطة بحسابات الإهلاك»).
/// </summary>
[TestFixture]
public class AssetGroupAccountMappingSeedTests
{
    [Test]
    public void EveryGroupMappingAccountExistsInChartAndIsPostable()
    {
        var chart = AccountSeedData.GetBlueprints();
        var accountsByCode = chart.ToDictionary(a => a.Code, StringComparer.Ordinal);
        var groups = AssetGroupSeedData.GetAssetGroups()
            .Where(g => g.Code.Contains('-'))
            .ToDictionary(g => g.Code, StringComparer.Ordinal);

        foreach (var (groupCode, mapping) in AssetGroupSeedData.AccountMappings)
        {
            groups.ShouldContainKey(groupCode,
                $"Mapping {groupCode} has no matching asset group seed");

            foreach (var (role, code) in new[]
            {
                ("AssetAccount", mapping.AssetAccountCode),
                ("AccumulatedDepreciation", mapping.AccumulatedDepreciationAccountCode),
                ("DepreciationExpense", mapping.DepreciationExpenseAccountCode),
                ("Disposal", mapping.DisposalAccountCode)
            })
            {
                accountsByCode.ShouldContainKey(code,
                    $"Mapping {groupCode}.{role} references account {code} missing from the chart");

                accountsByCode[code].IsPostable.ShouldBeTrue(
                    $"Mapping {groupCode}.{role} references account {code} which is not postable");
            }
        }
    }

    [Test]
    public void EveryDepreciableSubGroupHasMapping()
    {
        var groups = AssetGroupSeedData.GetAssetGroups()
            .Where(g => g.Code.Count(c => c == '-') >= 2 && g.IsDepreciable)
            .Select(g => g.Code)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var groupCode in groups)
        {
            AssetGroupSeedData.AccountMappings.ShouldContainKey(groupCode,
                $"Depreciable asset group {groupCode} has no account mapping — depreciation posting will fail");
        }
    }
}
