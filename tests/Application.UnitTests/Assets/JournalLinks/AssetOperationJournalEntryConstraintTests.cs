using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.Data.Configurations.Assets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.JournalLinks;

/// <summary>
/// FR-092, FR-093 / research D19: the link-shape constraint is the <em>only</em>
/// thing standing between a malformed row and the ledger, so its SQL is asserted
/// literally here. T039 proves the same constraint against a real SQL Server; the
/// two are complementary â€” this one fails fast on a typo, that one proves the
/// database enforces it.
/// </summary>
[TestFixture]
public class AssetOperationJournalEntryConstraintTests
{
    private static ApplicationDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=(none);Database=(none);Trusted_Connection=True;")
            .Options;
        return new ApplicationDbContext(options);
    }

    private static string LinkShapeSql() =>
        CheckConstraintsFor(typeof(AssetOperationJournalEntry))
            .Single(c => c.Name == AssetOperationJournalEntryConfiguration.LinkShapeConstraint)
            .Sql;

    private static IReadOnlyList<(string Name, string Sql)> CheckConstraintsFor(Type entityType)
    {
        using var ctx = NewContext();
        // Check constraints are not kept in the read-optimized model.
        var designTime = ctx.GetService<IDesignTimeModel>().Model;
        return designTime.FindEntityType(entityType)!.GetCheckConstraints()
            .Select(c => (Name: c.Name!, Sql: c.Sql))
            .ToList();
    }

    [Test]
    public void LinkShapeConstraint_Exists_AndIsTheOnlyCheckOnTheTable()
    {
        var constraints = CheckConstraintsFor(typeof(AssetOperationJournalEntry));

        constraints.Count.ShouldBe(1);
        constraints[0].Name.ShouldBe(AssetOperationJournalEntryConfiguration.LinkShapeConstraint);
    }

    [Test]
    public void LinkShapeConstraint_AdmitsTheProducedShapeWithAllFourAllocationFieldsNull()
    {
        var sql = LinkShapeSql();

        sql.ShouldContain("[LinkPurpose] = 0");
        sql.ShouldContain("[JournalEntryLineId] IS NULL");
        sql.ShouldContain("[AssetRegistrationLineId] IS NULL");
        sql.ShouldContain("[AllocationRole] IS NULL");
        sql.ShouldContain("[AllocatedBaseAmount] IS NULL");
    }

    [Test]
    public void LinkShapeConstraint_AdmitsTheAllocationShapeOnlyWithAPositiveAmount()
    {
        var sql = LinkShapeSql();

        sql.ShouldContain("[LinkPurpose] = 1");
        sql.ShouldContain("[JournalEntryLineId] IS NOT NULL");
        sql.ShouldContain("[AssetRegistrationLineId] IS NOT NULL");
        sql.ShouldContain("[AllocationRole] IS NOT NULL");
        sql.ShouldContain("[AllocatedBaseAmount] IS NOT NULL");
        sql.ShouldContain("[AllocatedBaseAmount] > 0");
    }

    [Test]
    public void LinkShapeConstraint_JoinsTheTwoShapesWithOrRatherThanTwoSeparateConstraints()
    {
        var sql = LinkShapeSql();

        // Two independently-evaluated single-shape constraints would reject every
        // row of either shape, leaving the table permanently unwritable (D19).
        sql.ShouldContain(" OR ");
        sql.ShouldStartWith("(([LinkPurpose] = 0");
    }

    [Test]
    public void ProducedRow_HasNoAllocationDetail_ByConstruction()
    {
        var produced = new AssetOperationJournalEntry
        {
            AssetOperationId = 1,
            JournalEntryId = 10,
            LinkPurpose = ERP_Government.Domain.Assets.Enums.AssetJournalLinkPurpose.ProducedEntry,
            JournalEntryType = ERP_Government.Domain.Assets.Enums.AssetJournalEntryType.Recognition
        };

        produced.JournalEntryLineId.ShouldBeNull();
        produced.AssetRegistrationLineId.ShouldBeNull();
        produced.AllocationRole.ShouldBeNull();
        produced.AllocatedBaseAmount.ShouldBeNull();
    }
}