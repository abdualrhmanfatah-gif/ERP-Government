using ERP_Government.Application.Assets.Assets.Queries.GetAssetById;
using ERP_Government.Application.Assets.Operations.Queries.GetOperationById;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Assets;

/// <summary>
/// FR-045, FR-045a, FR-110: effective-dated carrying value and reversal visibility.
/// </summary>
[TestFixture]
public class AssetValuationAsOfDateTests : TestBase
{
    private const decimal RecognizedCost = 100m;

    private int _assetId;
    private int _originalOperationId;
    private int _reversalOperationId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        var groupId = await AssetTestFixtures.CreateAssetGroupAsync("AG-VAL-01");
        var asset = new Asset
        {
            Code = "AST-VAL-01",
            Name = "أصل مُقيَّم",
            AssetGroupId = groupId,
            Status = AssetAssetStatus.Registered,
            IsActive = true
        };
        await TestApp.AddAsync(asset);
        _assetId = asset.Id;

        // The original registration completed on 2025-01-15 and was later reversed by a
        // reversal completed on 2025-09-01. The original is persisted as Reversed: a
        // reversed original stays in the sum (§18 status rules), it is never erased.
        var original = new AssetOperation
        {
            OperationNumber = "ASOP-VAL-001",
            OperationType = AssetOperationType.Registration,
            OperationDate = new DateOnly(2025, 1, 15),
            Status = AssetOperationStatus.Reversed,
            Notes = "تسجيل مُعكوس لاحقًا"
        };
        await TestApp.AddAsync(original);
        _originalOperationId = original.Id;

        var reversal = new AssetOperation
        {
            OperationNumber = "ASOP-VAL-002",
            OperationType = AssetOperationType.Registration,
            OperationDate = new DateOnly(2025, 9, 1),
            Status = AssetOperationStatus.Completed,
            ReversalOfOperationId = original.Id,
            Notes = "عكس رجعي للتسجيل"
        };
        await TestApp.AddAsync(reversal);
        _reversalOperationId = reversal.Id;

        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.valuation.reader@local",
            PermissionCodes.AssetsView,
            PermissionCodes.AssetRegistrationsView);
    }

    [Test]
    [Ignore("blocked: AssetValuationService.LoadEffectsAsync loads no effects until the registration line tables land (spec US2 / T045–T046), so the pre- and post-reversal figures cannot be produced yet")]
    public async Task ReadingAsOfPastDate_IsUnaffectedByLaterReversal()
    {
        // The registration line behind this asset (RecognizedCost = 100, operation date
        // 2025-01-15) and its reversal line (operation date 2025-09-01) arrive with US2;
        // the projection then reads them as a signed sum filtered by the as-of date.
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var valuationService = scope.ServiceProvider.GetRequiredService<IAssetValuationService>();

        var before = await valuationService.GetValueAsync(_assetId, new DateOnly(2025, 6, 30));
        before.HasRecognizedSource.ShouldBeTrue();
        before.CurrentValue.ShouldBe(RecognizedCost);

        var after = await valuationService.GetValueAsync(_assetId, new DateOnly(2025, 12, 31));
        after.CurrentValue.ShouldBe(
            0m,
            "a completed reversal returns the value to exactly zero, never to minus the recognised cost (FR-045, research D21)");
    }

    [Test]
    public async Task AssetAndItsReversal_BothRemainVisibleAfterReversal()
    {
        var asset = await TestApp.FindAsync<Asset>(_assetId);
        asset.ShouldNotBeNull();

        var assetResult = await TestApp.SendAsync(new GetAssetByIdQuery(_assetId));
        assetResult.Succeeded.ShouldBeTrue();
        assetResult.Value.ShouldNotBeNull();

        var original = await TestApp.SendAsync(new GetOperationByIdQuery(_originalOperationId));
        original.Succeeded.ShouldBeTrue();
        original.Value!.Status.ShouldBe(AssetOperationStatus.Reversed);

        var reversal = await TestApp.SendAsync(new GetOperationByIdQuery(_reversalOperationId));
        reversal.Succeeded.ShouldBeTrue();
        reversal.Value!.Status.ShouldBe(AssetOperationStatus.Completed);

        var reversalRow = await TestApp.FindAsync<AssetOperation>(_reversalOperationId);
        reversalRow.ShouldNotBeNull();
        reversalRow!.ReversalOfOperationId.ShouldBe(_originalOperationId);

        // FR-110: nothing is erased because of a reversal. The dedicated asset-history
        // query (GetAssetHistoryQuery, T161) does not exist yet; until it lands, both
        // sides of the reversal must remain visible through the reads that do.
    }
}
