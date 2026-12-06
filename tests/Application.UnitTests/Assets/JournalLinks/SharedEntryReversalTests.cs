using ERP_Government.Application.Assets.JournalLinks.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.JournalLinks;

/// <summary>
/// FR-097: an entry the operation produced reverses whole; an entry it only draws on is
/// shared with every other operation that draws on it, so a whole-entry reversal is
/// refused and only the share may be touched.
/// </summary>
[TestFixture]
public class SharedEntryReversalTests
{
    [TestCase(AssetJournalLinkPurpose.ProducedEntry, ReversalScope.WholeEntry)]
    [TestCase(AssetJournalLinkPurpose.Allocation, ReversalScope.ShareOnly)]
    public void Scope_DependsOnHowTheLinkWasWritten(
        AssetJournalLinkPurpose purpose, ReversalScope expectedScope) =>
        SharedEntryReversal.Scope(purpose).ShouldBe(expectedScope);

    [Test]
    public void RefuseWholeEntryReversal_LetsAProducedEntryThrough()
    {
        var result = SharedEntryReversal.RefuseWholeEntryReversal(
            AssetJournalLinkPurpose.ProducedEntry);

        result.Succeeded.ShouldBeTrue(result.Message);
    }

    [Test]
    public void RefuseWholeEntryReversal_RefusesAnAllocation()
    {
        var result = SharedEntryReversal.RefuseWholeEntryReversal(
            AssetJournalLinkPurpose.Allocation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationShareNotReversible);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);
    }

    [Test]
    public void IsShared_IsFalseWhileOneOperationDrawsOnTheEntry() =>
        SharedEntryReversal.IsShared([10]).ShouldBeFalse();

    [Test]
    public void IsShared_IsFalseWhileTheSameOperationDrawsTwice() =>
        SharedEntryReversal.IsShared([10, 10]).ShouldBeFalse();

    [Test]
    public void IsShared_IsTrueOnceASecondOperationJoins() =>
        SharedEntryReversal.IsShared([10, 11]).ShouldBeTrue();
}
