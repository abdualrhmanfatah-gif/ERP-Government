using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.BackgroundJobs.Entities;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Infrastructure;

[TestFixture]
public class EfModelUnificationTests
{
    private static ApplicationDbContext NewRelationalContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=(none);Database=(none);Trusted_Connection=True;")
            .Options;
        return new ApplicationDbContext(options);
    }

    [Test]
    public void AuditTrail_HasLongDocumentId_DocumentKey128_AndBothCompositeIndexes()
    {
        using var ctx = NewRelationalContext();
        var entity = ctx.Model.FindEntityType(typeof(AuditTrail))!;

        var idProp = entity.FindProperty(nameof(AuditTrail.Id))!;
        idProp.ClrType.ShouldBe(typeof(long));
        idProp.GetColumnType().ShouldBe("bigint");

        var docIdProp = entity.FindProperty(nameof(AuditTrail.DocumentId))!;
        docIdProp.ClrType.ShouldBe(typeof(long?));
        docIdProp.GetColumnType().ShouldBe("bigint");

        var docKeyProp = entity.FindProperty(nameof(AuditTrail.DocumentKey))!;
        docKeyProp.ClrType.ShouldBe(typeof(string));
        docKeyProp.GetMaxLength().ShouldBe(128);

        var indexColumns = entity.GetIndexes()
            .Select(i => string.Join(",", i.Properties.Select(p => p.Name)))
            .ToList();

        indexColumns.ShouldContain($"{nameof(AuditTrail.DocumentType)},{nameof(AuditTrail.DocumentId)}");
        indexColumns.ShouldContain($"{nameof(AuditTrail.DocumentType)},{nameof(AuditTrail.DocumentKey)}");
    }

    [Test]
    public void CompositeKeyEntities_HaveNoPhantomIdProperty_AndKeepTruePrimaryKeys()
    {
        using var ctx = NewRelationalContext();

        var rolePerm = ctx.Model.FindEntityType(typeof(RolePermission))!;
        rolePerm.FindProperty("Id").ShouldBeNull();
        rolePerm.FindPrimaryKey()!.Properties.Select(p => p.Name)
            .ShouldBe([nameof(RolePermission.RoleId), nameof(RolePermission.PermissionId)]);
        rolePerm.FindProperty(nameof(IAuditableEntity.Created)).ShouldNotBeNull();
        rolePerm.FindProperty(nameof(IAuditableEntity.LastModified)).ShouldNotBeNull();

        var groupAttr = ctx.Model.FindEntityType(typeof(AssetGroupAttribute))!;
        groupAttr.FindProperty("Id").ShouldBeNull();
        groupAttr.FindPrimaryKey()!.Properties.Select(p => p.Name)
            .ShouldBe([nameof(AssetGroupAttribute.AssetGroupId), nameof(AssetGroupAttribute.AssetAttributeDefinitionId)]);
    }

    [Test]
    public void LongEntities_UseBigintIds_AndReclassifiedTechnicalEntitiesDropAuditColumns()
    {
        using var ctx = NewRelationalContext();

        foreach (var longType in new[]
        {
            typeof(JournalEntryLine),
            typeof(Notification),
            typeof(AuditTrail),
            typeof(SecurityAuditLog)
        })
        {
            var idProp = ctx.Model.FindEntityType(longType)!.FindProperty("Id")!;
            idProp.ClrType.ShouldBe(typeof(long));
            idProp.GetColumnType().ShouldBe("bigint");
        }

        var execLog = ctx.Model.FindEntityType(typeof(BackgroundJobExecutionLog))!;
        execLog.FindProperty(nameof(IAuditableEntity.Created)).ShouldBeNull();
        execLog.FindProperty(nameof(IAuditableEntity.CreatedBy)).ShouldBeNull();
        execLog.FindProperty(nameof(IAuditableEntity.LastModified)).ShouldBeNull();
        execLog.FindProperty(nameof(IAuditableEntity.LastModifiedBy)).ShouldBeNull();
    }

    [Test]
    public void DomainAssembly_HasNoOldNonGenericBaseClasses()
    {
        var domainTypes = typeof(BaseEntity<>).Assembly.GetTypes();

        domainTypes.Any(t => t.Name is "BaseEntity" or "BaseAuditableEntity" or "BaseLongEntity" or "BaseLongAuditableEntity")
            .ShouldBeFalse();
    }
}
