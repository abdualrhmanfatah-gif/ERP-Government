using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Infrastructure.Data.Configurations.Assets;
using ERP_Government.Infrastructure.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Infrastructure.IntegrationTests.Assets;

/// <summary>
/// T039 — the database itself must enforce the two admitted link shapes
/// (FR-092, FR-093, research D19, data-model §12.1): a produced row with all four
/// allocation fields null, or an allocation row with all four present and a
/// strictly positive amount — nothing else. Rejections are asserted as SQL Server
/// check-constraint violations (error 547 naming
/// <c>CK_AssetOperationJournalEntries_LinkShape</c>), so they hold regardless of
/// any handler-side validation.
/// </summary>
[TestFixture]
public sealed class AssetOperationJournalEntryConstraintTests : IntegrationTestBase
{
    private const int SyntheticRegistrationLineId = 7;
    private const decimal PositiveAmount = 100.55m;

    private LinkSeed _seed = null!;

    [SetUp]
    public async Task SeedLinkTargetsAsync() => _seed = await TestDataSeeder.SeedLinkTargetsAsync();

    [Test]
    public async Task ProducedShape_WithAllFourAllocationFieldsNull_Succeeds()
    {
        var row = await AcceptAsync(ProducedRow());

        var persisted = await LoadAsync(row.Id);
        persisted.LinkPurpose.ShouldBe(AssetJournalLinkPurpose.ProducedEntry);
        persisted.JournalEntryLineId.ShouldBeNull();
        persisted.AssetRegistrationLineId.ShouldBeNull();
        persisted.AllocationRole.ShouldBeNull();
        persisted.AllocatedBaseAmount.ShouldBeNull();
    }

    [Test]
    public async Task AllocationShape_WithAllFourFieldsPresentAndPositiveAmount_Succeeds()
    {
        var row = await AcceptAsync(AllocationRow(
            _seed.JournalEntryLineId,
            SyntheticRegistrationLineId,
            AssetAllocationRole.AssetGross,
            PositiveAmount));

        var persisted = await LoadAsync(row.Id);
        persisted.LinkPurpose.ShouldBe(AssetJournalLinkPurpose.Allocation);
        persisted.JournalEntryLineId.ShouldBe(_seed.JournalEntryLineId);
        persisted.AssetRegistrationLineId.ShouldBe(SyntheticRegistrationLineId);
        persisted.AllocationRole.ShouldBe(AssetAllocationRole.AssetGross);
        persisted.AllocatedBaseAmount.ShouldBe(PositiveAmount);
    }

    [TestCase(0)]
    [TestCase(-10)]
    [TestCase(100)]
    public async Task ProducedShape_WithAnyAllocatedBaseAmount_IsRejected(decimal amount)
    {
        var row = ProducedRow();
        row.AllocatedBaseAmount = amount;

        await RejectAsync(row, nameof(ProducedShape_WithAnyAllocatedBaseAmount_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [Test]
    public async Task ProducedShape_WithStrayAllocationRole_IsRejected()
    {
        var row = ProducedRow();
        row.AllocationRole = AssetAllocationRole.AssetGross;

        await RejectAsync(row, nameof(ProducedShape_WithStrayAllocationRole_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [Test]
    public async Task ProducedShape_WithStrayJournalEntryLineId_IsRejected()
    {
        var row = ProducedRow();
        row.JournalEntryLineId = _seed.JournalEntryLineId;

        await RejectAsync(row, nameof(ProducedShape_WithStrayJournalEntryLineId_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [Test]
    public async Task ProducedShape_WithFullAllocationFields_IsRejected()
    {
        var row = ProducedRow();
        row.JournalEntryLineId = _seed.JournalEntryLineId;
        row.AssetRegistrationLineId = SyntheticRegistrationLineId;
        row.AllocationRole = AssetAllocationRole.AssetGross;
        row.AllocatedBaseAmount = PositiveAmount;

        await RejectAsync(row, nameof(ProducedShape_WithFullAllocationFields_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [Test]
    public async Task AllocationShape_WithNullAllocatedBaseAmount_IsRejected()
    {
        var row = AllocationRow(
            _seed.JournalEntryLineId,
            SyntheticRegistrationLineId,
            AssetAllocationRole.AssetGross,
            amount: null);

        await RejectAsync(row, nameof(AllocationShape_WithNullAllocatedBaseAmount_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [TestCase(0)]
    [TestCase(-10.5)]
    public async Task AllocationShape_WithZeroOrNegativeAllocatedBaseAmount_IsRejected(decimal amount)
    {
        var row = AllocationRow(
            _seed.JournalEntryLineId,
            SyntheticRegistrationLineId,
            AssetAllocationRole.AssetGross,
            amount);

        await RejectAsync(row, nameof(AllocationShape_WithZeroOrNegativeAllocatedBaseAmount_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [Test]
    public async Task AllocationShape_WithMissingAllocationRole_IsRejected()
    {
        var row = AllocationRow(
            _seed.JournalEntryLineId,
            SyntheticRegistrationLineId,
            allocationRole: null,
            PositiveAmount);

        await RejectAsync(row, nameof(AllocationShape_WithMissingAllocationRole_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [Test]
    public async Task AllocationShape_WithMissingAssetRegistrationLineId_IsRejected()
    {
        var row = AllocationRow(
            _seed.JournalEntryLineId,
            assetRegistrationLineId: null,
            AssetAllocationRole.AssetGross,
            PositiveAmount);

        await RejectAsync(row, nameof(AllocationShape_WithMissingAssetRegistrationLineId_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [Test]
    public async Task AllocationShape_WithMissingJournalEntryLineId_IsRejected()
    {
        var row = AllocationRow(
            journalEntryLineId: null,
            SyntheticRegistrationLineId,
            AssetAllocationRole.AssetGross,
            PositiveAmount);

        await RejectAsync(row, nameof(AllocationShape_WithMissingJournalEntryLineId_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [Test]
    public async Task AllocationShape_WithNoAllocationFields_IsRejected()
    {
        var row = AllocationRow(
            journalEntryLineId: null,
            assetRegistrationLineId: null,
            allocationRole: null,
            amount: null);

        await RejectAsync(row, nameof(AllocationShape_WithNoAllocationFields_IsRejected));
        await AssertNoRowsPersistedAsync();
    }

    [TestCase(2)]
    [TestCase(-1)]
    [TestCase(7)]
    public async Task LinkPurpose_OutsideTheEnum_IsRejectedByTheDatabase(int linkPurpose)
    {
        // Raw SQL (parameterised) so no layer between the test and SQL Server can
        // pre-validate the enum value: only the check constraint can reject it.
        await using var context = TestDatabase.CreateContext();
        var exception = await Should.ThrowAsync<SqlException>(() =>
            context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO [AssetOperationJournalEntries]
                    ([AssetOperationId], [JournalEntryId], [LinkPurpose], [JournalEntryType])
                VALUES ({_seed.AssetOperationId}, {_seed.JournalEntryId}, {linkPurpose}, {(int)AssetJournalEntryType.Recognition})
                """,
                CancellationToken.None));

        AssertConstraintViolation(exception, nameof(LinkPurpose_OutsideTheEnum_IsRejectedByTheDatabase));
        await AssertNoRowsPersistedAsync();
    }

    private AssetOperationJournalEntry ProducedRow() => new()
    {
        AssetOperationId = _seed.AssetOperationId,
        JournalEntryId = _seed.JournalEntryId,
        LinkPurpose = AssetJournalLinkPurpose.ProducedEntry,
        JournalEntryType = AssetJournalEntryType.Recognition,
    };

    private AssetOperationJournalEntry AllocationRow(
        long? journalEntryLineId,
        int? assetRegistrationLineId,
        AssetAllocationRole? allocationRole,
        decimal? amount) => new()
    {
        AssetOperationId = _seed.AssetOperationId,
        JournalEntryId = _seed.JournalEntryId,
        LinkPurpose = AssetJournalLinkPurpose.Allocation,
        JournalEntryType = AssetJournalEntryType.Recognition,
        JournalEntryLineId = journalEntryLineId,
        AssetRegistrationLineId = assetRegistrationLineId,
        AllocationRole = allocationRole,
        AllocatedBaseAmount = amount,
    };

    private static async Task<AssetOperationJournalEntry> AcceptAsync(AssetOperationJournalEntry row)
    {
        await using var context = TestDatabase.CreateContext();
        context.AssetOperationJournalEntries.Add(row);
        await context.SaveChangesAsync();

        await using var verification = TestDatabase.CreateContext();
        (await verification.AssetOperationJournalEntries.CountAsync()).ShouldBe(1);
        return row;
    }

    private static async Task RejectAsync(AssetOperationJournalEntry row, string caseLabel)
    {
        await using var context = TestDatabase.CreateContext();
        context.AssetOperationJournalEntries.Add(row);

        var exception = await Should.ThrowAsync<DbUpdateException>(
            () => context.SaveChangesAsync());
        var sqlException = exception.InnerException.ShouldBeOfType<SqlException>();
        AssertConstraintViolation(sqlException, caseLabel);
    }

    private static void AssertConstraintViolation(SqlException exception, string caseLabel)
    {
        exception.Number.ShouldBe(547, caseLabel);
        exception.Message.ShouldContain(AssetOperationJournalEntryConfiguration.LinkShapeConstraint);
    }

    private static async Task AssertNoRowsPersistedAsync()
    {
        await using var verification = TestDatabase.CreateContext();
        (await verification.AssetOperationJournalEntries.CountAsync()).ShouldBe(0);
    }

    private static async Task<AssetOperationJournalEntry> LoadAsync(int id)
    {
        await using var context = TestDatabase.CreateContext();
        return await context.AssetOperationJournalEntries.AsNoTracking().SingleAsync(m => m.Id == id);
    }
}
