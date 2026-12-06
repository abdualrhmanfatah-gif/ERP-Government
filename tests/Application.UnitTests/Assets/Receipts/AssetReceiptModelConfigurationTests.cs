using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Receipts;

[TestFixture]
public class AssetReceiptModelConfigurationTests
{
    private static ApplicationDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    [Test]
    public void Receipt_HeaderKey_IsTheOperationIdAndIdIsNotMapped()
    {
        using var ctx = NewContext();
        var entity = ctx.Model.FindEntityType(typeof(AssetReceipt))!;

        entity.FindPrimaryKey()!.Properties.Select(p => p.Name).ShouldBe(["AssetOperationId"]);
        entity.FindProperty("Id").ShouldBeNull();
    }

    [Test]
    public void ReceiptLine_HasUniqueOperationAndLineNumberIndex()
    {
        using var ctx = NewContext();
        var entity = ctx.Model.FindEntityType(typeof(AssetReceiptLine))!;

        var index = entity.GetIndexes()
            .Single(i => i.Properties.Select(p => p.Name).SequenceEqual(["AssetOperationId", "LineNumber"]));
        index.IsUnique.ShouldBeTrue();
    }

    [Test]
    public void ReceiptLine_HasRowVersionConcurrencyTokenAndNoQuantityColumn()
    {
        using var ctx = NewContext();
        var entity = ctx.Model.FindEntityType(typeof(AssetReceiptLine))!;

        entity.FindProperty("RowVersion")!.IsConcurrencyToken.ShouldBeTrue();
        entity.FindProperty("Quantity").ShouldBeNull();
    }

    [Test]
    public void Receipt_Header_And_Lines_AreMapped()
    {
        using var ctx = NewContext();

        ctx.Model.FindEntityType(typeof(AssetReceipt)).ShouldNotBeNull();
        ctx.Model.FindEntityType(typeof(AssetReceiptLine)).ShouldNotBeNull();
    }
}
