using System.Reflection;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Common;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets;

/// <summary>
/// FR-018a / research D18: every asset line key is an <c>int</c> from
/// <see cref="BaseEntity{TKey}"/>, and <c>JournalEntryLineId</c> is the module's only
/// <c>long</c> because <c>JournalEntryLine.Id</c> is one. Concurrency is
/// <c>RowVersion</c>, never key width.
/// </summary>
[TestFixture]
public class AssetLineKeyTypeTests
{
    private static ApplicationDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    /// <summary>Every entity of the asset module, discovered so a later story's line is covered without editing this file.</summary>
    private static readonly Type[] AssetEntities =
        typeof(AssetOperation).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false }
                        && t.Namespace == typeof(AssetOperation).Namespace)
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Every line entity, plus the ledger link this suite names explicitly.</summary>
    private static readonly Type[] LineEntities =
        AssetEntities
            .Where(t => t.Name.EndsWith("Line", StringComparison.Ordinal)
                        || t == typeof(AssetOperationJournalEntry))
            .ToArray();

    /// <summary>The only names FR-018a lets be <c>long</c>; research D18 names both, the second one not landing yet.</summary>
    private static readonly string[] AllowedLongProperties =
    [
        nameof(AssetOperationJournalEntry.JournalEntryLineId),
        "JournalEntryLineIdTo",
    ];

    [TestCaseSource(nameof(LineEntities))]
    public void LineEntity_UsesIntKeyFromBaseEntity(Type lineType)
    {
        typeof(BaseEntity<int>).IsAssignableFrom(lineType).ShouldBeTrue();
        typeof(BaseEntity<long>).IsAssignableFrom(lineType).ShouldBeFalse();

        var id = lineType.GetProperty(nameof(BaseEntity<int>.Id));
        id.ShouldNotBeNull();
        id!.PropertyType.ShouldBe(typeof(int));
    }

    /// <summary>
    /// FR-018a in the negative: beyond the two named journal-line references, no
    /// property of any asset-module entity may be a <c>long</c> — concurrency is
    /// <c>RowVersion</c>, never key width (research D18).
    /// </summary>
    [Test]
    public void NoAssetEntity_ExposesALongPropertyOutsideTheAllowedReferences()
    {
        var longProperties = AssetEntities
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p.PropertyType == typeof(long) || p.PropertyType == typeof(long?))
            .Select(p => p.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Non-vacuous: the module carries its one long reference today, so the
        // allow-list below is checked against a real long rather than nothing.
        longProperties.ShouldContain(nameof(AssetOperationJournalEntry.JournalEntryLineId));

        longProperties
            .Where(name => !AllowedLongProperties.Contains(name))
            .ShouldBeEmpty();
    }

    [Test]
    public void JournalLink_OnlyTheJournalLineReferenceIsLong()
    {
        using var ctx = NewContext();
        var entity = ctx.Model.FindEntityType(typeof(AssetOperationJournalEntry))!;

        entity.FindProperty(nameof(AssetOperationJournalEntry.JournalEntryLineId))!
            .ClrType.ShouldBe(typeof(long?));

        entity.FindProperty(nameof(AssetOperationJournalEntry.AssetOperationId))!
            .ClrType.ShouldBe(typeof(int));
        entity.FindProperty(nameof(AssetOperationJournalEntry.AssetRegistrationLineId))!
            .ClrType.ShouldBe(typeof(int?));
        entity.FindProperty(nameof(AssetOperationJournalEntry.JournalEntryId))!
            .ClrType.ShouldBe(typeof(int));
        entity.FindProperty(nameof(AssetOperationJournalEntry.AllocatedBaseAmount))!
            .ClrType.ShouldBe(typeof(decimal?));
    }

    [Test]
    public void JournalLink_HasNoAuditColumnsAndNoConcurrencyToken()
    {
        using var ctx = NewContext();
        var entity = ctx.Model.FindEntityType(typeof(AssetOperationJournalEntry))!;

        entity.FindProperty("Created").ShouldBeNull();
        entity.FindProperty("LastModified").ShouldBeNull();
        entity.FindProperty("RowVersion").ShouldBeNull();
    }

    [Test]
    public void JournalLink_AllocatedAmountIsDecimal23Point2()
    {
        // A relational provider is required for column types to be materialised;
        // the model is built without opening a connection.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=(none);Database=(none);Trusted_Connection=True;")
            .Options;
        using var ctx = new ApplicationDbContext(options);

        var property = ctx.Model.FindEntityType(typeof(AssetOperationJournalEntry))!
            .FindProperty(nameof(AssetOperationJournalEntry.AllocatedBaseAmount))!;

        property.GetColumnType().ShouldBe("decimal(23,2)");
    }

    [Test]
    public void JournalLink_IndexesTheAllocationHeadroomPath()
    {
        using var ctx = NewContext();
        var entity = ctx.Model.FindEntityType(typeof(AssetOperationJournalEntry))!;

        var indexed = entity.GetIndexes()
            .Select(i => string.Join(",", i.Properties.Select(p => p.Name)))
            .ToList();

        indexed.ShouldContain(nameof(AssetOperationJournalEntry.JournalEntryLineId));
        indexed.ShouldContain(nameof(AssetOperationJournalEntry.AssetOperationId));
        indexed.ShouldContain(nameof(AssetOperationJournalEntry.JournalEntryId));
    }
}