using ERP_Government.Application.Common.Security;

namespace ERP_Government.Application.FinancialSettings.Commands.ClosingEntries;

// M9 — ترحيل الإقفال السنوي: ينشئ قيد Posted متوازناً (تصفير الإيرادات والمصروفات على 2822
// + سطر النتيجة وفق قرارات صاحب المشروع)، على سجل إقفال معتمد فقط (M12).
[Authorize(Policy = PermissionCodes.ClosingEntriesPost)]
public class PostClosingEntryCommand : IRequest<Result<int>>
{
    public int Id { get; init; }
}

public class PostClosingEntryCommandValidator : AbstractValidator<PostClosingEntryCommand>
{
    public PostClosingEntryCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Closing entry ID is required.");
    }
}
