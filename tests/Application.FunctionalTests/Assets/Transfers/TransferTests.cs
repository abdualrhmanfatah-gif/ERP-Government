using System.Reflection;
using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Transfers.Commands.CreateTransfer;
using ERP_Government.Application.Assets.Transfers.Commands.ExecuteTransfer;
using ERP_Government.Application.Assets.Transfers.Common;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Organization.Entities;

namespace ERP_Government.Application.FunctionalTests.Assets.Transfers;

/// <summary>
/// T095 / FR-052, FR-055: several assets move in one document, and the rows the
/// database ends up holding carry custody before-and-after values only — no
/// amount, no currency, and no ledger entry anywhere, because a transfer is an
/// administrative change and never a financial one.
/// </summary>
[TestFixture]
public class TransferTests : TestBase
{
    private const string PreparerLogin = "assets.transfer.preparer@local";
    private const string ApproverLogin = "assets.transfer.approver@local";

    private static readonly string[] MoneyWords =
        ["Amount", "Currency", "Price", "Value", "Total", "Proceeds", "Cost", "Rate"];

    private int _sourceLocationId;
    private int _targetLocationId;
    private int _sourceDepartmentId;
    private int _assetOneId;
    private int _assetTwoId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();

        _sourceLocationId = await AssetTestFixtures.CreateLocationAsync("LOC-TR-SRC");
        _targetLocationId = await AssetTestFixtures.CreateLocationAsync("LOC-TR-DST");
        _sourceDepartmentId = await CreateDepartmentAsync("OU-TR-SRC");

        var groupId = await AssetTestFixtures.CreateAssetGroupAsync("GRP-TR");
        _assetOneId = await AddAssetAsync("AST-TR-001", groupId);
        _assetTwoId = await AddAssetAsync("AST-TR-002", groupId);
    }

    [Test]
    public async Task One_document_moves_several_assets_and_persists_no_money()
    {
        await RunAsPreparerAsync();
        var created = await TestApp.SendAsync(new CreateTransferCommand(
            [
                new TransferLineInput(_assetOneId, ToLocation: TransferTarget.Set(_targetLocationId)),
                new TransferLineInput(_assetTwoId, ToLocation: TransferTarget.Set(_targetLocationId)),
            ],
            OperationDate: new DateOnly(2025, 1, 15),
            Reason: "نقل جماعي إلى موقع الاستلام",
            Notes: "مستند اختبار النقل الجماعي"));
        created.Succeeded.ShouldBeTrue($"{created.Code}: {string.Join(", ", created.Errors)}");
        var operationId = created.Value!.AssetOperationId;

        await SubmitAsync(operationId);
        await ApproveAsync(operationId);

        await RunAsApproverAsync();
        var execute = await TestApp.SendAsync(new ExecuteTransferCommand(operationId));
        execute.Succeeded.ShouldBeTrue($"{execute.Code}: {string.Join(", ", execute.Errors)}");

        // The custody change landed on both cards (FR-052).
        var cards = (await TestApp.WhereAsync<Asset>(a =>
                a.Id == _assetOneId || a.Id == _assetTwoId))
            .OrderBy(a => a.Id).ToList();
        cards.Count.ShouldBe(2);
        foreach (var card in cards)
        {
            card.LocationId.ShouldBe(_targetLocationId);
            card.DepartmentId.ShouldBe(_sourceDepartmentId);
            card.EmployeeId.ShouldBeNull();
        }

        var lines = await TestApp.WhereAsync<AssetTransferLine>(
            l => l.AssetOperationId == operationId);
        lines.Count.ShouldBe(2);
        foreach (var line in lines)
        {
            line.FromLocationId.ShouldBe(_sourceLocationId);
            line.ToLocationId.ShouldBe(_targetLocationId);
            line.OccurredAt.ShouldNotBeNull();
        }

        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Completed);
        operation.OperationType.ShouldBe(AssetOperationType.Transfer);
        operation.Reason.ShouldBe("نقل جماعي إلى موقع الاستلام");
        operation.Notes.ShouldBe("مستند اختبار النقل الجماعي");
        operation.ExecutedById.ShouldBe(TestApp.GetUserId());
        operation.HasLedgerEffect().ShouldBeFalse();

        // FR-055: nothing money-shaped exists on the transfer's own tables.
        foreach (var type in new[] { typeof(AssetTransfer), typeof(AssetTransferLine) })
        {
            var money = type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => p.Name)
                .Where(name => MoneyWords.Any(word =>
                    name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            money.ShouldBeEmpty($"{type.Name} must not persist {string.Join(", ", money)}");
        }

        // And no entry was produced, linked, or even requested (FR-055).
        var links = await TestApp.WhereAsync<AssetOperationJournalEntry>(
            l => l.AssetOperationId == operationId);
        links.ShouldBeEmpty();

        var messages = await TestApp.WhereAsync<OutboxMessage>(
            m => m.AggregateId == operationId.ToString());
        messages.ShouldBeEmpty();

        var entries = await TestApp.WhereAsync<JournalEntry>(
            e => e.SourceId == operationId);
        entries.ShouldBeEmpty();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static async Task SubmitAsync(int operationId)
    {
        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var submit = await TestApp.SendAsync(
            new SubmitOperationCommand(operationId, operation!.RowVersion));
        submit.Succeeded.ShouldBeTrue($"{submit.Code}: {string.Join(", ", submit.Errors)}");
    }

    private static async Task ApproveAsync(int operationId)
    {
        await RunAsApproverAsync();
        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var approve = await TestApp.SendAsync(new ApproveOperationCommand(
            operationId, operation!.RowVersion, Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue($"{approve.Code}: {string.Join(", ", approve.Errors)}");
    }

    private static async Task<int> CreateDepartmentAsync(string code)
    {
        var department = new OrganizationalUnit
        {
            Code = code,
            Name = $"إدارة {code}",
            IsActive = true
        };
        await TestApp.AddAsync(department);
        return department.Id;
    }

    private async Task<int> AddAssetAsync(string code, int groupId)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            AssetGroupId = groupId,
            Status = AssetAssetStatus.Active,
            IsActive = true,
            LocationId = _sourceLocationId,
            DepartmentId = _sourceDepartmentId
        };
        await TestApp.AddAsync(asset);
        return asset.Id;
    }

    private static Task RunAsPreparerAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            PreparerLogin,
            PermissionCodes.AssetTransfersPrepare,
            PermissionCodes.AssetTransfersSubmit);

    private static Task RunAsApproverAsync() =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(
            ApproverLogin,
            PermissionCodes.AssetTransfersApprove,
            PermissionCodes.AssetTransfersExecute);
}
