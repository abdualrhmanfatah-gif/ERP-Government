using ERP_Government.Application.FinancialSettings.Common.DTOs;
using ERP_Government.Application.FinancialSettings.Common.Services;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.FinancialSettings.ClosingEntries;

/// <summary>
/// حسابات مقترح الإقفال (M8/M9) — وفق DEP-044 النسخة 2 (حسابات المجموعة 28):
/// تصفير الإيرادات (مدين) والمصروفات (دائن) على حساب العمليات الجاري للقطاع 2814،
/// عجز: مدين 1743 / دائن 281x — فائض: مدين 281x / دائن 2822 ثم مدين 2822 / دائن 2221،
/// تعادل: تصفير بلا قيد نتيجة — مع الضوابط: 281x = 0 و2822 = 0 بعد التسلسل والقيد متوازن.
/// </summary>
[TestFixture]
public class ClosingProposalCalculatorTests
{
    private const int RevenueAccountId = 401;   // 414221
    private const int ExpenseAccountId = 301;   // 36211
    private const int OperationsAccountId = 814;    // 2814
    private const int SurplusAccountId = 822;   // 2822
    private const int SurplusResultAccountId = 221; // 2221
    private const int LossAccountId = 743;      // 1743

    private static Dictionary<string, int> ResultAccounts() => new(StringComparer.Ordinal)
    {
        ["2814"] = OperationsAccountId,
        ["2822"] = SurplusAccountId,
        ["2221"] = SurplusResultAccountId,
        ["1743"] = LossAccountId
    };

    private static List<ClosingProposalCalculator.AccountNet> Nets(
        decimal revenueNet,
        decimal expenseNet,
        decimal operationsOpeningDebit = 0m,
        decimal surplusOpeningCredit = 0m)
    {
        var nets = new List<ClosingProposalCalculator.AccountNet>
        {
            new(RevenueAccountId, "414221", "إيرادات حصة الحكومة في التقاعد",
                TotalDebit: revenueNet < 0 ? -revenueNet : 0m,
                TotalCredit: revenueNet > 0 ? revenueNet : 0m),
            new(ExpenseAccountId, "36211", "معاشات التقاعد (أساسي + بدلات)",
                TotalDebit: expenseNet > 0 ? expenseNet : 0m,
                TotalCredit: expenseNet < 0 ? -expenseNet : 0m)
        };

        if (operationsOpeningDebit != 0m)
        {
            nets.Add(new ClosingProposalCalculator.AccountNet(
                OperationsAccountId, "2814", "العمليات الجارية لقطاع الخدمات",
                TotalDebit: operationsOpeningDebit > 0 ? operationsOpeningDebit : 0m,
                TotalCredit: operationsOpeningDebit < 0 ? -operationsOpeningDebit : 0m));
        }

        if (surplusOpeningCredit != 0m)
        {
            nets.Add(new ClosingProposalCalculator.AccountNet(
                SurplusAccountId, "2822", "فائض النشاط الجاري",
                TotalDebit: surplusOpeningCredit < 0 ? -surplusOpeningCredit : 0m,
                TotalCredit: surplusOpeningCredit > 0 ? surplusOpeningCredit : 0m));
        }

        return nets;
    }

    private static decimal FinalOperationsNet(decimal openingDebit, List<ClosingProposalLineDto> lines) =>
        openingDebit + lines.Where(l => l.AccountCode == "2814").Sum(l => l.Debit - l.Credit);

    private static decimal FinalSurplusCredit(decimal openingCredit, List<ClosingProposalLineDto> lines) =>
        openingCredit + lines.Where(l => l.AccountCode == "2822").Sum(l => l.Credit - l.Debit);

    [Test]
    public void Deficit_ClosesTo1743_Via2814_And2814EndsZero()
    {
        // إيراد 300، مصروف 800 → عجز 500: مدين 1743 / دائن 2814.
        var proposal = ClosingProposalCalculator.Build(
            Nets(revenueNet: 300m, expenseNet: 800m),
            ResultAccounts());

        proposal.ResultType.ShouldBe("Loss");
        proposal.NetResult.ShouldBe(-500m);

        // القيد متوازن
        proposal.Lines.Sum(l => l.Debit).ShouldBe(proposal.Lines.Sum(l => l.Credit));

        // سطر النتيجة: مدين 1743 / دائن 2814
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "1743" && l.IsResult && l.Debit == 500m);
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2814" && l.IsResult && l.Credit == 500m);
        proposal.Lines.ShouldNotContain(l => l.AccountCode == "2822");

        // مقابلا التصفير على 2814: دائن 300 (الإيرادات) ومدين 800 (المصروفات)
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2814" && !l.IsResult && l.Credit == 300m);
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2814" && !l.IsResult && l.Debit == 800m);

        // الضوابط: 2814 = 0 و2822 = 0 بعد التسلسل
        FinalOperationsNet(0m, proposal.Lines).ShouldBe(0m);
        FinalSurplusCredit(0m, proposal.Lines).ShouldBe(0m);
    }

    [Test]
    public void Surplus_ClosesVia2822To2221_And2814EndsZero()
    {
        // إيراد 1000، مصروف 600 → فائض 400: مدين 2814/دائن 2822 ثم مدين 2822/دائن 2221.
        var proposal = ClosingProposalCalculator.Build(
            Nets(revenueNet: 1000m, expenseNet: 600m),
            ResultAccounts());

        proposal.ResultType.ShouldBe("Surplus");
        proposal.NetResult.ShouldBe(400m);
        proposal.Lines.Sum(l => l.Debit).ShouldBe(proposal.Lines.Sum(l => l.Credit));

        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2814" && l.IsResult && l.Debit == 400m);
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2822" && l.IsResult && l.Credit == 400m);
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2822" && l.IsResult && l.Debit == 400m);
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2221" && l.IsResult && l.Credit == 400m);
        proposal.Lines.ShouldNotContain(l =>
            l.AccountCode == "1743" && l.IsResult);

        FinalOperationsNet(0m, proposal.Lines).ShouldBe(0m);
        FinalSurplusCredit(0m, proposal.Lines).ShouldBe(0m);
    }

    [Test]
    public void Surplus_WithOpeningBalance_On2822_TransfersItTo2221_And2822EndsZero()
    {
        // إيراد 1000، مصروف 600، رصيد افتتاحي دائن 100 على 2822 (مثل بذور الافتتاحية).
        var proposal = ClosingProposalCalculator.Build(
            Nets(revenueNet: 1000m, expenseNet: 600m, surplusOpeningCredit: 100m),
            ResultAccounts());

        proposal.ResultType.ShouldBe("Surplus");
        proposal.NetResult.ShouldBe(400m);
        proposal.Lines.Sum(l => l.Debit).ShouldBe(proposal.Lines.Sum(l => l.Credit));

        // ترحيل رصيد 2822 الافتتاحي: مدين 2822 / دائن 2221 بقيمة 100
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2822" && l.IsResult && l.Debit == 100m);
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2221" && l.IsResult && l.Credit == 100m);

        FinalOperationsNet(0m, proposal.Lines).ShouldBe(0m);
        FinalSurplusCredit(100m, proposal.Lines).ShouldBe(0m);
    }

    [Test]
    public void Balanced_WhenRevenueEqualsExpense_NoResultLines()
    {
        var proposal = ClosingProposalCalculator.Build(
            Nets(revenueNet: 500m, expenseNet: 500m),
            ResultAccounts());

        proposal.ResultType.ShouldBe("Balanced");
        proposal.NetResult.ShouldBe(0m);
        proposal.Lines.Sum(l => l.Debit).ShouldBe(proposal.Lines.Sum(l => l.Credit));
        proposal.Lines.ShouldNotContain(l => l.IsResult);

        FinalOperationsNet(0m, proposal.Lines).ShouldBe(0m);
        FinalSurplusCredit(0m, proposal.Lines).ShouldBe(0m);
    }

    [Test]
    public void LegacyDebitBalance_On2814_SettlesTo1743_And2814EndsZero()
    {
        // رصيد تاريخي مدين على 2814 بلا نشاط إيرادي/مصروبي — يُسوَّى: مدين 1743 / دائن 2814.
        var legacyDebit = 1_078_255_449.60m;
        var proposal = ClosingProposalCalculator.Build(
            Nets(revenueNet: 0m, expenseNet: 0m, operationsOpeningDebit: legacyDebit),
            ResultAccounts());

        proposal.ResultType.ShouldBe("Loss");
        proposal.Lines.Sum(l => l.Debit).ShouldBe(proposal.Lines.Sum(l => l.Credit));
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "1743" && l.IsResult && l.Debit == legacyDebit);
        proposal.Lines.ShouldContain(l =>
            l.AccountCode == "2814" && l.IsResult && l.Credit == legacyDebit);

        FinalOperationsNet(legacyDebit, proposal.Lines).ShouldBe(0m);
    }

    [Test]
    public void DebitBalance_On2822_IsRejected()
    {
        // رصيد مدين على 2822 — لا معالجة آلية (DEP-044 §2.5).
        Should.Throw<InvalidOperationException>(() => ClosingProposalCalculator.Build(
            Nets(revenueNet: 100m, expenseNet: 50m, surplusOpeningCredit: -30m),
            ResultAccounts()));
    }

    [Test]
    public void MissingResultAccounts_Throws()
    {
        Should.Throw<InvalidOperationException>(() => ClosingProposalCalculator.Build(
            Nets(100m, 50m),
            new Dictionary<string, int>(StringComparer.Ordinal)));
    }
}
