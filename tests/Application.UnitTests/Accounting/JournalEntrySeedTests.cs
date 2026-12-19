using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.Data.Seeds;
using ERP_Government.Domain.Accounting.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Accounting;

[TestFixture]
public class JournalEntrySeedTests
{
    [Test]
    public void AllSeedEntries_AreBalanced()
    {
        foreach (var entry in JournalEntrySeedData.All)
        {
            var totalDebit = entry.Lines.Sum(line => line.Debit);
            var totalCredit = entry.Lines.Sum(line => line.Credit);

            totalDebit.ShouldBe(totalCredit, $"{entry.EntryNumber} must balance");
        }
    }

    [Test]
    public void AllSeedEntries_UseExistingPostableAccounts()
    {
        var accounts = AccountSeedData.GetBlueprints().ToDictionary(account => account.Code);

        foreach (var entry in JournalEntrySeedData.All)
        {
            foreach (var line in entry.Lines)
            {
                accounts.ShouldContainKey(line.AccountCode);
                accounts[line.AccountCode].IsPostable.ShouldBeTrue(
                    $"Account '{line.AccountCode}' must be postable");
            }
        }
    }

    [Test]
    public void OpeningEntry_IsTheOnlyOpeningTypeAndStartsTheFiscalYear()
    {
        var openingEntries = JournalEntrySeedData.All
            .Where(entry => entry.EntryType == MoveEntryType.Opening)
            .ToList();

        openingEntries.Count.ShouldBe(1);
        openingEntries[0].FiscalYearNumber.ShouldBe(2025);
        openingEntries[0].DocumentDate.ShouldBe(new DateOnly(2025, 1, 1));
    }

    [Test]
    public void SeedOptions_OpeningBalances_AreDisabledByDefault()
    {
        new SeedOptions().OpeningBalances.ShouldBeFalse();
    }
}
