using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Infrastructure.Data.Seeds;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Accounting;

/// <summary>
/// سلامة الدليل المحاسبي المزروع: تفرّد الأكواد، الهرمية، مشتقات IsPostable وNormalBalance،
/// واكتمال المجموعات القاعية التي يعتمد عليها AccountingChartSeeder.
/// </summary>
[TestFixture]
public class AccountingChartSeedTests
{
    private static List<Account> Chart() => AccountSeedData.GetBlueprints();


    [Test]
    public void AccountCodes_AreUnique()
    {
        var codes = Chart().Select(account => account.Code).ToList();

        codes.Count.ShouldBe(codes.Distinct().Count(),
            $"Duplicate account codes: {string.Join(", ", codes.GroupBy(c => c).Where(g => g.Count() > 1).Select(g => g.Key))}");
    }


    [Test]
    public void Hierarchy_EveryChildStartsWithExistingParent()
    {
        var chart = Chart();
        var codes = chart.Select(account => account.Code).ToHashSet(StringComparer.Ordinal);

        foreach (var account in chart.Where(account => account.Level > 3))
        {
            var parentCode = AccountSeedData.GetParentCode(account.Code);
            parentCode.ShouldNotBeNull();

            codes.ShouldContain(parentCode,
                $"Account '{account.Code}' has no parent '{parentCode}' in the chart");
            account.Code.StartsWith(parentCode, StringComparison.Ordinal).ShouldBeTrue(
                $"Account '{account.Code}' must start with parent '{parentCode}'");
        }
    }


    [Test]
    public void Level_MatchesCodeLength()
    {
        foreach (var account in Chart())
        {
            ((int)account.Level).ShouldBe(account.Code.Length,
                $"Account '{account.Code}' level must equal its code length");
        }
    }


    [Test]
    public void Postable_LeavesPostable_HeadersNot()
    {
        var chart = Chart();
        var parentCodes = chart
            .Where(account => account.Level > 3)
            .Select(account => AccountSeedData.GetParentCode(account.Code)!)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var account in chart)
        {
            if (parentCodes.Contains(account.Code))
            {
                account.IsPostable.ShouldBeFalse($"Header account '{account.Code}' must not be postable");
            }
            else
            {
                account.IsPostable.ShouldBeTrue(
                    $"Leaf account '{account.Code}' ({account.Name}) must be postable");
            }
        }
    }


    [Test]
    public void NormalBalance_FollowsSection()
    {
        foreach (var account in Chart())
        {
            var expected = account.Code[0] switch
            {
                '1' or '3' => NormalBalanceType.Debit,
                '2' or '4' => NormalBalanceType.Credit,
                _ => throw new InvalidOperationException(
                    $"Unknown section '{account.Code[0]}' for account '{account.Code}'")
            };

            account.NormalBalance.ShouldBe(expected,
                $"Account '{account.Code}' ({account.Name}) normal balance must follow its section");
        }
    }


    [Test]
    public void Groups_EveryAccountMapsToAnExistingLevelThreeAccount()
    {
        var levelThreeCodes = Chart()
            .Where(account => account.Level == 3)
            .Select(account => account.Code)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var account in Chart())
        {
            var groupCode = account.Code[..3];
            levelThreeCodes.ShouldContain(groupCode,
                $"Account '{account.Code}' maps to group '{groupCode}' but no level-3 account defines it");
        }
    }


    [Test]
    public void Groups_LevelTwoSections_MatchBaseGroupDefinitions()
    {
        // يجب أن يغطي baseDefinitions في AccountingChartSeeder كل قسم من خانتين يظهر في الدليل؛
        // وإلا يرمي ValidateGroupDefinitions خطأ «must have a parent» وقت الزرع.
        var knownBaseSections = new HashSet<string>
        {
            "11", "12", "13", "14", "15", "16", "17", "18",
            "21", "22", "23", "24", "25", "26", "27", "28",
            "31", "32", "33", "34", "35", "36",
            "41", "42", "43", "45"
        };

        var chartSections = Chart()
            .Select(account => account.Code[..2])
            .ToHashSet(StringComparer.Ordinal);

        foreach (var section in chartSections)
        {
            knownBaseSections.ShouldContain(section,
                $"Section '{section}' has no base group definition in AccountingChartSeeder");
        }
    }
}
