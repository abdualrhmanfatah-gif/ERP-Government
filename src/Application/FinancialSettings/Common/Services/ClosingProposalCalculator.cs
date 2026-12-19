using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.DTOs;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.FinancialSettings.Common.Services;

/// <summary>
/// حاسبة مقترح الإقفال السنوي (M8/M9) — يشاركها عرض المقترح (GetClosingEntryByIdQuery)
/// وترحيل الإقفال (PostClosingEntryCommand) لضمان أن ما يُعرض هو ما يُرحَّل.
/// الأرصدة الصافية تُحسب من قيود Posted للسنة؛ الحسابات النتيجة تُحلَّ بالكود.
///
/// المعالجة المعتمدة (DEP-044 النسخة 2 — عبر حسابات المجموعة 28):
/// 1) الإيرادات (القسم 4) تُقفل مديناً والمصروفات (القسم 3) تُقفل دائناً على حساب
///    العمليات الجاري للقطاع (لهذا النشر: 2814).
/// 2) عجز: مدين 1743 / دائن 281x. فائض: مدين 281x / دائن 2822 ثم مدين 2822 / دائن 2221.
/// 3) تعادل: التصفير فقط — بلا قيد نتيجة.
/// 4) رصيد 2822 الدائن داخل السنة يُرحَّل مدين 2822 / دائن 2221 — و2822 = 0 بعد التسلسل.
/// الضوابط: 281x = 0 و2822 = 0 بعد التسلسل والقيد متوازن — وإلا يُرفض التوليد.
/// </summary>
public static class ClosingProposalCalculator
{
    public readonly record struct AccountNet(
        int AccountId,
        string Code,
        string Name,
        decimal TotalDebit,
        decimal TotalCredit);

    /// <summary>أكواد حسابات النتائج وفق قرارات صاحب المشروع (DEP-044 النسخة 2).</summary>
    public const string SectorOperationsAccountCode = "2814";
    public const string CurrentSurplusAccountCode = "2822";
    public const string CurrentSurplusResultAccountCode = "2221";
    public const string CurrentLossAccountCode = "1743";

    /// <summary>حساب العمليات الجاري للقطاع لهذا النشر (DEP-044 §2.1 — إعداد لكل جهة، الافتراضي 2814).</summary>
    public const string SectorOperationsAccountName = "العمليات الجارية لقطاع الخدمات";

    /// <summary>الأرصدة الصافية لكل حساب من قيود Posted للسنة — مصدر واحد للعرض والترحيل.</summary>
    public static async Task<List<AccountNet>> GetAccountNetsAsync(
        IApplicationDbContext context,
        int fiscalYearId,
        CancellationToken cancellationToken)
    {
        var rows = await context.JournalEntryLines
            .Where(l => l.JournalEntry.FiscalYearId == fiscalYearId
                        && l.JournalEntry.EntryStatus == EntryStatus.Posted)
            .Select(l => new AccountRow(l.AccountId, l.Account.Code, l.Account.Name, l.Debit, l.Credit))
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => row.AccountId)
            .Select(group =>
            {
                var first = group.First();
                return new AccountNet(
                    first.AccountId,
                    first.Code,
                    first.Name,
                    group.Sum(row => row.Debit),
                    group.Sum(row => row.Credit));
            })
            .ToList();
    }

    /// <summary>معرّفات حسابات النتائج (2814/2822/2221/1743) بالكود.</summary>
    public static async Task<Dictionary<string, int>> GetResultAccountIdsAsync(
        IApplicationDbContext context,
        CancellationToken cancellationToken)
    {
        return await context.Accounts
            .Where(a => a.Code == SectorOperationsAccountCode
                        || a.Code == CurrentSurplusAccountCode
                        || a.Code == CurrentSurplusResultAccountCode
                        || a.Code == CurrentLossAccountCode)
            .ToDictionaryAsync(a => a.Code, a => a.Id, StringComparer.Ordinal, cancellationToken);
    }

    private sealed record AccountRow(int AccountId, string Code, string Name, decimal Debit, decimal Credit);

    public static ClosingProposalDto Build(
        IReadOnlyCollection<AccountNet> accountNets,
        IReadOnlyDictionary<string, int> resultAccountIdsByCode)
    {
        if (!resultAccountIdsByCode.TryGetValue(SectorOperationsAccountCode, out var operationsAccountId) ||
            !resultAccountIdsByCode.TryGetValue(CurrentSurplusAccountCode, out var surplusAccountId) ||
            !resultAccountIdsByCode.TryGetValue(CurrentSurplusResultAccountCode, out var surplusResultAccountId) ||
            !resultAccountIdsByCode.TryGetValue(CurrentLossAccountCode, out var lossAccountId))
        {
            throw new InvalidOperationException(
                "Result accounts 2814 / 2822 / 2221 / 1743 were not found in the chart of accounts.");
        }

        var lines = new List<ClosingProposalLineDto>();

        // الإيرادات (القسم 4): تُصفَّر مديناً؛ والمصروفات (القسم 3): تُصفَّر دائناً.
        // الصافي الموجب على الجهة الطبيعية هو ما يُقفل؛ والسالب يعكس الاتجاه.
        var totalRevenue = 0m;
        var totalExpense = 0m;

        foreach (var net in accountNets)
        {
            if (net.Code.Length == 0)
            {
                continue;
            }

            if (net.Code[0] == '4')
            {
                var credit = net.TotalCredit - net.TotalDebit; // صافي رصيد دائن
                totalRevenue += credit;
                if (credit > 0)
                {
                    lines.Add(Line(net, Debit: credit, Credit: 0m));
                }
                else if (credit < 0)
                {
                    lines.Add(Line(net, Debit: 0m, Credit: -credit));
                }
            }
            else if (net.Code[0] == '3')
            {
                var debit = net.TotalDebit - net.TotalCredit; // صافي رصيد مدين
                totalExpense += debit;
                if (debit > 0)
                {
                    lines.Add(Line(net, Debit: 0m, Credit: debit));
                }
                else if (debit < 0)
                {
                    lines.Add(Line(net, Debit: -debit, Credit: 0m));
                }
            }
        }

        // مقابل التصفير على حساب العمليات الجاري للقطاع (DEP-044 §2.1):
        // إقفال الإيرادات: مدين القسم 4 / دائن 281x؛ إقفال المصروفات: مدين 281x / دائن القسم 3.
        AddCounterpartLine(lines, operationsAccountId, SectorOperationsAccountCode, SectorOperationsAccountName, totalRevenue, creditWhenPositive: true);
        AddCounterpartLine(lines, operationsAccountId, SectorOperationsAccountCode, SectorOperationsAccountName, totalExpense, creditWhenPositive: false);

        // رصيد 281x داخل السنة (مدين موجب) قبل سطور التحويل — يشمل أي رصيد سابق داخل قيود السنة.
        var preOperationsNet = accountNets
            .Where(net => net.Code == SectorOperationsAccountCode)
            .Select(net => net.TotalDebit - net.TotalCredit)
            .FirstOrDefault();

        // بعد سطور التصفير ومقابلاتها يصبح صافي 281x مديناً =
        // رصيده السابق + المصروفات − الإيرادات؛ سطر التحويل يعكسه بالكامل حتى 281x = 0.
        var operationsNet = preOperationsNet + totalExpense - totalRevenue;

        if (operationsNet > 0)
        {
            // عجز: مدين 1743 / دائن 281x (DEP-044 §2.2)
            lines.Add(ResultLine(lossAccountId, CurrentLossAccountCode, "خسائر الدورة الحالية", Debit: operationsNet));
            lines.Add(ResultLine(operationsAccountId, SectorOperationsAccountCode, SectorOperationsAccountName, Credit: operationsNet));
        }
        else if (operationsNet < 0)
        {
            // فائض: مدين 281x / دائن 2822 ثم مدين 2822 / دائن 2221 (DEP-044 §2.3)
            var surplus = -operationsNet;
            lines.Add(ResultLine(operationsAccountId, SectorOperationsAccountCode, SectorOperationsAccountName, Debit: surplus));
            lines.Add(ResultLine(surplusAccountId, CurrentSurplusAccountCode, "فائض النشاط الجاري", Credit: surplus));
            lines.Add(ResultLine(surplusAccountId, CurrentSurplusAccountCode, "فائض النشاط الجاري", Debit: surplus));
            lines.Add(ResultLine(surplusResultAccountId, CurrentSurplusResultAccountCode, "فائض الدورة الحالية", Credit: surplus));
        }

        // رصيد 2822 داخل السنة (دائن موجب) قبل التحويل — يشمل رصيد الافتتاح إن وُجد.
        var openingSurplusCredit = accountNets
            .Where(net => net.Code == CurrentSurplusAccountCode)
            .Select(net => net.TotalCredit - net.TotalDebit)
            .FirstOrDefault();

        if (openingSurplusCredit > 0)
        {
            // ترحيل رصيد 2822 إلى 2221 حتى 2822 = 0 (DEP-044 §2.5).
            lines.Add(ResultLine(surplusAccountId, CurrentSurplusAccountCode, "فائض النشاط الجاري", Debit: openingSurplusCredit));
            lines.Add(ResultLine(surplusResultAccountId, CurrentSurplusResultAccountCode, "فائض الدورة الحالية", Credit: openingSurplusCredit));
        }
        else if (openingSurplusCredit < 0)
        {
            // رصيد مدين على 2822 — لا معالجة آلية حتى يصدر توجيه صريح (DEP-044 §2.5).
            throw new InvalidOperationException(
                $"Account {CurrentSurplusAccountCode} has an in-year debit balance of {-openingSurplusCredit}. " +
                "Manual treatment is required before closing (DEP-044 §2.5) — the closing proposal was not generated.");
        }

        // ضوابط الإقفال (DEP-044 §3): 281x = 0 و2822 = 0 بعد التسلسل + القيد متوازن.
        var finalOperationsNet = preOperationsNet
            + lines.Where(l => l.AccountCode == SectorOperationsAccountCode).Sum(l => l.Debit - l.Credit);
        var finalSurplusNet = openingSurplusCredit
            + lines.Where(l => l.AccountCode == CurrentSurplusAccountCode).Sum(l => l.Credit - l.Debit);
        var totalDebit = lines.Sum(l => l.Debit);
        var totalCredit = lines.Sum(l => l.Credit);

        if (finalOperationsNet != 0m || finalSurplusNet != 0m || totalDebit != totalCredit)
        {
            throw new InvalidOperationException(
                $"Closing proposal self-check failed: 281x net ({finalOperationsNet}), 2822 net ({finalSurplusNet}), " +
                $"debits ({totalDebit}) != credits ({totalCredit}).");
        }

        return new ClosingProposalDto
        {
            ResultType = operationsNet > 0 ? "Loss" : operationsNet < 0 ? "Surplus" : "Balanced",
            TotalRevenue = totalRevenue,
            TotalExpense = totalExpense,
            NetResult = totalRevenue - totalExpense,
            Lines = lines
        };
    }

    private static void AddCounterpartLine(
        List<ClosingProposalLineDto> lines,
        int accountId,
        string code,
        string name,
        decimal net,
        bool creditWhenPositive)
    {
        if (net == 0m)
        {
            return;
        }

        var isCredit = creditWhenPositive ? net > 0 : net < 0;
        lines.Add(new ClosingProposalLineDto
        {
            AccountId = accountId,
            AccountCode = code,
            AccountName = name,
            Debit = isCredit ? 0m : Math.Abs(net),
            Credit = isCredit ? Math.Abs(net) : 0m,
            IsResult = false
        });
    }

    private static ClosingProposalLineDto ResultLine(int accountId, string code, string name, decimal Debit = 0m, decimal Credit = 0m) => new()
    {
        AccountId = accountId,
        AccountCode = code,
        AccountName = name,
        Debit = Debit,
        Credit = Credit,
        IsResult = true
    };

    private static ClosingProposalLineDto Line(AccountNet net, decimal Debit, decimal Credit) => new()
    {
        AccountId = net.AccountId,
        AccountCode = net.Code,
        AccountName = net.Name,
        Debit = Debit,
        Credit = Credit,
        IsResult = false
    };
}
