using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Domain.UnitTests.Assets;

/// <summary>
/// Contract tests for the enum inventory in <c>data-model.md</c> §13.
///
/// Every enum is persisted as <c>int</c> with explicit values, so these tests
/// pin the numeric contract: a renumbered member silently reinterprets rows in
/// a re-baselined database, and a duplicated value makes the int round-trip
/// lossy.
/// </summary>
[TestFixture]
public class AssetOperationEnumContractTests
{
    private static readonly (Type EnumType, string[] Expected)[] Contracts =
    [
        (typeof(AssetOperationType), ["Receipt:1", "Registration:2", "Transfer:3", "Disposal:4", "Revaluation:5", "Impairment:6", "Depreciation:7", "Count:8"]),
        (typeof(AssetOperationStatus), ["Draft:0", "Submitted:1", "Approved:2", "Completed:3", "Cancelled:4", "Reversed:5"]),
        (typeof(AssetAssetStatus), ["Draft:0", "Registered:1", "Active:2", "UnderMaintenance:3"]),
        (typeof(AssetCondition), ["Serviceable:0", "NeedsRepair:1", "OutOfService:2", "Defective:3"]),
        (typeof(AssetInspectionStatus), ["PendingInspection:0", "Accepted:1", "Rejected:2"]),
        (typeof(AssetRegistrationSource), ["Receipt:1", "OpeningBalance:2", "Count:3", "Direct:4"]),
        (typeof(AssetDisposalMethod), ["Sale:0", "WriteOff:1", "Loss:2", "Donation:3"]),
        (typeof(AssetRevaluationMeasurementBasis), ["FairValue:0", "ReplacementCost:1", "RecoverableAmount:2", "RealisableValue:3"]),
        (typeof(AssetAccumulatedAmountsTreatment), ["RestateGross:0", "RestateNet:1", "TransferAccumulated:2"]),
        (typeof(AssetImpairmentAction), ["Recognise:0", "Recover:1"]),
        (typeof(AssetImpairmentAssessmentBasis), ["ValueInUse:0", "FairValueLessCosts:1", "MarketApproach:2"]),
        (typeof(AssetDepreciationMethod), ["StraightLine:0", "DecliningBalance:1", "UnitsOfProduction:2"]),
        (typeof(AssetProrationConvention), ["None:0", "Daily:1", "Monthly:2", "Yearly:3"]),
        (typeof(AssetCountType), ["Comprehensive:0", "Partial:1"]),
        (typeof(AssetCountFoundState), ["NotExamined:0", "Found:1", "NotFound:2", "Unverifiable:3"]),
        (typeof(AssetJournalLinkPurpose), ["ProducedEntry:0", "Allocation:1"]),
        (typeof(AssetJournalEntryType), ["Recognition:0", "Depreciation:1", "Disposal:2", "Revaluation:3", "Impairment:4", "Reversal:5"]),
        (typeof(AssetAllocationRole), ["AssetGross:0", "AccumulatedDepreciation:1", "AccumulatedImpairment:2"]),

        // Retained as-is (D7) — pinned so a future "cleanup" cannot renumber them.
        (typeof(AssetAcquisitionType), ["Purchase:0", "Grant:1", "Transfer:2", "Donation:3", "Inherited:4", "SelfConstructed:5"]),

        // Reused (D7).
        (typeof(AssetAttributeDataType), ["Text:1", "Integer:2", "Decimal:3", "Date:4", "Boolean:5"]),
        (typeof(AccountingMode), ["CreateEntry:0", "LinkExistingEntry:1"]),
        (typeof(MissedPeriodsPolicy), ["CurrentPeriodOnly:0", "CatchUp:1"])
    ];

    public static IEnumerable<TestCaseData> EnumContracts()
    {
        foreach (var (enumType, expected) in Contracts)
        {
            yield return new TestCaseData(enumType, expected).SetName($"{enumType.Name}_HasExplicitValues");
        }
    }

    [TestCaseSource(nameof(EnumContracts))]
    public void Enum_HasExplicitValues(Type enumType, string[] expected)
    {
        var actual = Enum.GetNames(enumType)
            .Select(name => $"{name}:{(int)Enum.Parse(enumType, name)}")
            .ToArray();

        actual.ShouldBe(expected);
    }

    [TestCaseSource(nameof(EnumContracts))]
    public void Enum_HasNoDuplicateValues(Type enumType, string[] expected)
    {
        var values = Enum.GetValues(enumType).Cast<int>().ToArray();

        values.Distinct().Count().ShouldBe(values.Length);
    }

    [TestCaseSource(nameof(EnumContracts))]
    public void Enum_RoundTripsThroughItsStoredInt(Type enumType, string[] expected)
    {
        foreach (var name in Enum.GetNames(enumType))
        {
            var stored = (int)Enum.Parse(enumType, name);

            // The stored int must resolve back to a defined member carrying the
            // same numeric value — an undefined value would round-trip to null
            // or throw when EF materialises the column.
            Enum.IsDefined(enumType, stored).ShouldBeTrue();
            Convert.ToInt32(Enum.ToObject(enumType, stored)).ShouldBe(stored);
        }

        expected.Length.ShouldBe(Enum.GetValues(enumType).Length);
    }

    [Test]
    public void AssetOperationType_HasEightMembers_WithReceiptNotNumberedZero()
    {
        Enum.GetValues<AssetOperationType>().Length.ShouldBe(8);

        // A zero-valued operation type would collide with the Draft default a
        // row carries before the type is assigned.
        ((int)AssetOperationType.Receipt).ShouldBe(1);
    }

    [Test]
    public void AssetOperationStatus_StartsAtZero_SoDraftIsTheStoredDefault()
    {
        ((int)AssetOperationStatus.Draft).ShouldBe(0);
    }

    [Test]
    public void AssetAssetStatus_OmitsDisposedAndWrittenOff()
    {
        // Disposal and write-off are outcomes of an AssetDisposal operation,
        // not states of the asset itself.
        Enum.GetNames<AssetAssetStatus>().ShouldNotContain("Disposed");
        Enum.GetNames<AssetAssetStatus>().ShouldNotContain("WrittenOff");
    }
}
