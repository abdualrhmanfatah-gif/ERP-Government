namespace ERP_Government.Application.FinancialSettings.Common.DTOs;

// M8 — مقترح الإقفال المحسوب عند الطلب من قيود Posted للسنة (بلا مخطط جديد).
// وفق قرارات صاحب المشروع: تصفير الإيرادات (مدين) والمصروفات (دائن) على 2822،
// ثم نتيجة النشاط: فائض (مدين 2822 / دائن 2221) أو خسارة (مدين 1743 / دائن 2822)،
// بحيث 2822 = 0 بعد التسلسل و1743 يُرحَّل كما هو.
public class ClosingProposalDto
{
    /// <summary>Surplus | Loss | Balanced.</summary>
    public string ResultType { get; init; } = string.Empty;
    public decimal TotalRevenue { get; init; }
    public decimal TotalExpense { get; init; }
    /// <summary>موجب = فائض، سالب = خسارة، صفر = متوازن.</summary>
    public decimal NetResult { get; init; }
    public List<ClosingProposalLineDto> Lines { get; init; } = [];
}

public class ClosingProposalLineDto
{
    public int AccountId { get; init; }
    public string AccountCode { get; init; } = string.Empty;
    public string AccountName { get; init; } = string.Empty;
    public decimal Debit { get; init; }
    public decimal Credit { get; init; }
    /// <summary>true لسطر نتيجة النشاط (2822/2221/1743) — يُعرض منفصلاً في الواجهة.</summary>
    public bool IsResult { get; init; }
}
