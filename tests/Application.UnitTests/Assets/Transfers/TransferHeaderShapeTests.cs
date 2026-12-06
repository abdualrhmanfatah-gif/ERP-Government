using System.Reflection;
using ERP_Government.Application.Assets.Transfers.Commands.CreateTransfer;
using ERP_Government.Application.Assets.Transfers.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Transfers;

/// <summary>
/// FR-051: a transfer is an administrative custody change, so the header exists
/// only as the operation's key. The reason, the notes, and every money concept
/// belong to other documents; if any of them appears on the transfer's own
/// tables the story has quietly become a financial one.
/// </summary>
[TestFixture]
public class TransferHeaderShapeTests
{
    private static readonly string[] HeaderProperties =
        ["AssetOperation", "AssetOperationId", "DomainEvents", "Id", "Lines"];

    private static readonly string[] MoneyWords =
        ["Amount", "Currency", "Price", "Value", "Total", "Proceeds", "Cost", "Rate"];

    [Test]
    public void The_header_carries_only_the_operation_key()
    {
        var properties = typeof(AssetTransfer)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal);

        properties.ShouldBe(HeaderProperties, ignoreOrder: true);
    }

    [Test]
    public void The_header_and_the_line_declare_no_money()
    {
        foreach (var type in new[] { typeof(AssetTransfer), typeof(AssetTransferLine) })
        {
            var offenders = type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => p.Name)
                .Where(name => MoneyWords.Any(word =>
                    name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            offenders.ShouldBeEmpty($"{type.Name} must not declare money.");
        }
    }

    [Test]
    public void The_reason_and_the_notes_are_read_from_the_operation_only()
    {
        typeof(AssetTransfer).GetProperty("Reason").ShouldBeNull();
        typeof(AssetTransfer).GetProperty("Notes").ShouldBeNull();
        typeof(AssetTransferLine).GetProperty("Reason").ShouldBeNull();

        typeof(AssetOperation).GetProperty("Reason").ShouldNotBeNull();
        typeof(AssetOperation).GetProperty("Notes").ShouldNotBeNull();
    }

    [Test]
    public async Task Creating_a_transfer_stores_the_reason_and_the_notes_on_the_operation()
    {
        using var data = new AssetOperationTestData();
        var asset = new Asset
        {
            Code = "AST-SHAPE",
            Name = "أصل الشكل",
            Status = AssetAssetStatus.Active,
            IsActive = true,
            AssetGroup = data.Group
        };
        var location = new Location { Code = "LOC-SHAPE", Name = "الموقع" };
        data.Context.Assets.Add(asset);
        data.Context.Locations.Add(location);
        data.Context.SaveChanges();

        var create = new CreateTransferCommandHandler(data.Context, data.Sequence.Object);
        var created = await create.Handle(
            new CreateTransferCommand(
                [new TransferLineInput(asset.Id, ToLocation: TransferTarget.Set(location.Id))],
                OperationDate: new DateOnly(2026, 1, 15),
                Reason: "تجديد توزيع العهدة",
                Notes: "معاينة المخزن قبل التسليم"),
            CancellationToken.None);

        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");

        var operation = data.Context.AssetOperations
            .Single(o => o.Id == created.Value!.AssetOperationId);
        operation.Reason.ShouldBe("تجديد توزيع العهدة");
        operation.Notes.ShouldBe("معاينة المخزن قبل التسليم");
        operation.OperationType.ShouldBe(AssetOperationType.Transfer);

        var header = data.Table<AssetTransfer>().ShouldHaveSingleItem();
        header.AssetOperationId.ShouldBe(operation.Id);
    }
}
