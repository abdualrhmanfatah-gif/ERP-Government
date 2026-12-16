using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.FinancialSettings.Entities;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// رأس مستند إضافة التكلفة (DEP-043): مستند واحد لأصل واحد يضيف مبلغاً إلى
/// تكلفة الأصل، ويُرحَّل بقيد من حساب الأصل (مدين) إلى حساب مقابل يُختار في
/// المستند (دائن).
/// </summary>
/// <remarks>
/// المستند بلا جدول سطور: الرأس هو المستند كله. لذلك يحمل <see cref="AssetId"/>
/// مباشرة — استثناء موثّق من FR-016 التي تنص على أن <c>AssetOperation</c> بلا
/// <c>AssetId</c>؛ العملية المركزية تبقى بلا أصل، والأصل يعيش على هذا الرأس.
/// </remarks>
public class AssetCostAddition : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>الأصل المستهدف؛ واحد فقط لكل مستند (DEP-043).</summary>
    public int AssetId { get; set; }

    /// <summary>المبلغ بعملة المستند (DEP-043)؛ موجب دائماً.</summary>
    public decimal Amount { get; set; }

    public int CurrencyId { get; set; }

    /// <summary>يُجمَّد عند التنفيذ، ولا يُعاد حسابه لاحقاً (FR-047).</summary>
    public decimal? ExchangeRate { get; set; }

    public DateOnly? ExchangeRateDate { get; set; }

    /// <summary>المبلغ بالعملة الأساسية، مجمّد عند التنفيذ؛ مصدر التقييم والترحيل.</summary>
    public decimal? AmountBase { get; set; }

    /// <summary>الحساب الدائن المقابل، يُختار لكل مستند (DEP-043).</summary>
    public int CounterAccountId { get; set; }

    public string? DocumentNumber { get; set; }

    public DateOnly? DocumentDate { get; set; }

    public string? Notes { get; set; }

    public AssetOperation? AssetOperation { get; set; }
    public Asset? Asset { get; set; }
    public Currency? Currency { get; set; }
    public Account? CounterAccount { get; set; }
}
