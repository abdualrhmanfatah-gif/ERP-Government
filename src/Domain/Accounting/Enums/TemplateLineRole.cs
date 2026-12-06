namespace ERP_Government.Domain.Accounting.Enums;

/// <summary>
/// Designates which role a journal entry template line plays in a depreciation entry.
/// Lives under Accounting because it is consumed only by
/// <see cref="ERP_Government.Domain.Accounting.Entities.JournalEntryTemplateLine"/>;
/// it was misfiled under Domain/Assets/Enums, where deleting the assets enums in
/// DEP-034 would have broken the Accounting build.
/// </summary>
public enum TemplateLineRole
{
    Fixed = 0,
    GroupDepreciationAccount = 1,
    DepreciationExpense = 2,
    AccumulatedDepreciation = 3
}
