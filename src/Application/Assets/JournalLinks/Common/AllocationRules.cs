using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.JournalLinks.Common;

/// <summary>
/// The allocation rules the contract states for <c>AllocateExistingEntryLine</c>
/// (FR-093…FR-097): what a row must carry, which account and direction each role
/// demands, how much of a journal line may still be taken, and how a shared entry may
/// be reversed. Stated as pure functions so the shape and the arithmetic can be
/// asserted without a database.
/// </summary>
public static class AllocationRules
{
    /// <summary>FR-093: all four allocation fields, and a strictly positive amount.</summary>
    public static Result Fields(
        long journalEntryLineId,
        int assetRegistrationLineId,
        AssetAllocationRole? allocationRole,
        decimal? allocatedBaseAmount)
    {
        if (journalEntryLineId <= 0
            || assetRegistrationLineId <= 0
            || allocationRole is null
            || allocatedBaseAmount is null
            || allocatedBaseAmount <= 0m)
        {
            return Result.Failure(
                ErrorCodes.Assets.AllocationFieldsRequired, ErrorCategory.Validation,
                "سطر القيد وسطر التسجيل ودور التخصيص والمبلغ الموجب إلزامية",
                "AllocatedBaseAmount");
        }

        return Result.Success();
    }

    /// <summary>
    /// FR-095: the account on the journal line and its debit/credit direction must be
    /// the ones the role names — the asset's account on the debit side, its
    /// accumulated depreciation and impairment accounts on the credit side.
    /// </summary>
    public static Result RoleMatch(
        AssetAllocationRole allocationRole,
        int journalLineAccountId,
        bool isDebit,
        AssetGroup? assetGroup)
    {
        if (assetGroup is null)
            return RoleMismatch("مجموعة أصول سطر التسجيل غير محددة");

        int? expectedAccountId = allocationRole switch
        {
            AssetAllocationRole.AssetGross => assetGroup.AssetAccountId,
            AssetAllocationRole.AccumulatedDepreciation => assetGroup.AccumulatedDepreciationAccountId,
            AssetAllocationRole.AccumulatedImpairment => assetGroup.AccumulatedImpairmentAccountId,
            _ => null
        };

        var expectedDebit = allocationRole == AssetAllocationRole.AssetGross;

        if (expectedAccountId is not int accountId)
            return RoleMismatch("حساب مجموعة الأصول غير مكتمل لدور التخصيص المطلوب");

        if (journalLineAccountId != accountId)
            return RoleMismatch("حساب سطر القيد لا يطابق دور التخصيص");

        if (isDebit != expectedDebit)
            return RoleMismatch(expectedDebit
                ? "دور قيمة الأصل يُخصم على جانب المدين"
                : "دور المجمع يُخصم على جانب الدائن");

        return Result.Success();
    }

    private static Result RoleMismatch(string message) =>
        Result.Failure(
            ErrorCodes.Assets.AllocationRoleMismatch, ErrorCategory.BusinessRule, message);

    /// <summary>
    /// FR-094: the requested amount plus what is already taken may never pass the line's
    /// available base amount. FR-096: both sides of the comparison are base amounts —
    /// no rate ever enters here.
    /// </summary>
    public static Result Headroom(
        decimal alreadyAllocated,
        decimal requested,
        decimal availableBaseAmount)
    {
        if (alreadyAllocated + requested > availableBaseAmount)
            return Result.Failure(
                ErrorCodes.Assets.AllocationExceedsAvailableAmount, ErrorCategory.BusinessRule,
                availableBaseAmount == 0m
                    ? "لا يوجد مبلغ متاح مثبَّت على سطر القيد للتخصيص"
                    : "مجموع التخصيصات يتجاوز المبلغ المتاح من سطر القيد");

        return Result.Success();
    }

    /// <summary>
    /// FR-096: the available amount is the line's own base amount as it was frozen when
    /// the entry posted; a line with no frozen base amount offers nothing to allocate.
    /// </summary>
    public static decimal AvailableBaseAmount(PostingSnapshot? snapshot, long journalEntryLineId) =>
        snapshot?.Lines.FirstOrDefault(l => l.JournalEntryLineId == journalEntryLineId)?.BaseAmount ?? 0m;
}

/// <summary>
/// FR-097: how a link may be reversed. An entry the operation produced is its own, so
/// it reverses whole; an entry the operation only draws on is shared with every other
/// operation that draws on it, so only this operation's share may be touched.
/// </summary>
public static class SharedEntryReversal
{
    /// <summary>FR-097: the scope a reversal of this link is allowed to take.</summary>
    public static ReversalScope Scope(AssetJournalLinkPurpose linkPurpose) =>
        linkPurpose == AssetJournalLinkPurpose.ProducedEntry
            ? ReversalScope.WholeEntry
            : ReversalScope.ShareOnly;

    /// <summary>
    /// Refuses the whole-entry reversal of a link that only draws on a shared entry;
    /// the caller must reverse its share instead.
    /// </summary>
    public static Result RefuseWholeEntryReversal(AssetJournalLinkPurpose linkPurpose) =>
        linkPurpose == AssetJournalLinkPurpose.ProducedEntry
            ? Result.Success()
            : Result.Failure(
                ErrorCodes.Assets.AllocationShareNotReversible, ErrorCategory.BusinessRule,
                "لا يُعكس القيد كاملًا لعملية مرتبطة بقيد مشترك؛ تُعالج حصتها فقط");

    /// <summary>Whether an entry is shared: more than one operation draws on it.</summary>
    public static bool IsShared(IReadOnlyCollection<int> assetOperationIdsOnEntry) =>
        assetOperationIdsOnEntry.Distinct().Count() > 1;
}

public enum ReversalScope
{
    /// <summary>The entry belongs to the operation being reversed.</summary>
    WholeEntry = 0,

    /// <summary>The entry is shared; only the operation's own share reverses.</summary>
    ShareOnly = 1
}
