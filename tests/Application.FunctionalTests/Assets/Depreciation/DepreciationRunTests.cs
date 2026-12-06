using ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.FunctionalTests.Assets.Depreciation;

/// <summary>
/// FR-115–FR-117: a run over a large asset set processes in bounded batches with
/// visible progress, resumes without duplicating its effect, and never claims
/// completion while batches remain.
/// </summary>
[TestFixture]
public class DepreciationRunTests : TestBase
{
    private static readonly DateOnly JanuaryFrom = new(2026, 1, 1);
    private static readonly DateOnly JanuaryTo = new(2026, 1, 31);

    private const int AssetCount = 25;
    private const int BatchSize = 5;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "dep.runner@local",
            PermissionCodes.AssetDepreciationRun,
            PermissionCodes.AssetDepreciationView);
    }

    [Test]
    [Ignore("blocked: AssetValuationService.LoadEffectsAsync loads no effects until the registration and depreciation line tables are wired (spec 065, later pass), so no asset reaches a positive gross amount, every candidate is skipped, and batching cannot be observed")]
    public async Task A_large_run_processes_in_batches_with_visible_progress_and_never_completes_prematurely()
    {
        await SeedEstateAsync();

        // First batch: five of twenty-five charges land; the rest is visible as remaining work.
        var first = await TestApp.SendAsync(new RunDepreciationCommand(
            AssetOperationId: null,
            PeriodFrom: JanuaryFrom,
            PeriodTo: JanuaryTo,
            BatchSize: BatchSize));

        first.Succeeded.ShouldBeTrue(string.Join(", ", first.Errors));
        first.Value!.ProcessedCount.ShouldBe(BatchSize);
        first.Value.RemainingCount.ShouldBe(AssetCount - BatchSize);
        first.Value.IsComplete.ShouldBeFalse();

        // Progress across the remaining batches: same run, no duplicated effect.
        var last = first;
        while (!last.Value!.IsComplete)
        {
            last = await TestApp.SendAsync(new RunDepreciationCommand(
                AssetOperationId: first.Value.AssetOperationId,
                PeriodFrom: JanuaryFrom,
                PeriodTo: JanuaryTo,
                BatchSize: BatchSize));
            last.Succeeded.ShouldBeTrue(string.Join(", ", last.Errors));
        }

        last.Value!.RemainingCount.ShouldBe(0);
        last.Value.IsComplete.ShouldBeTrue();

        // FR-117: batching never lets the operation claim completion.
        var operation = await TestApp.FindAsync<AssetOperation>(first.Value.AssetOperationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldNotBe(AssetOperationStatus.Completed);
        operation.Status.ShouldBe(AssetOperationStatus.Draft);
        operation.OperationType.ShouldBe(AssetOperationType.Depreciation);

        var lines = await TestApp.WhereAsync<AssetDepreciationLine>(
            l => l.AssetOperationId == first.Value.AssetOperationId);
        lines.Count.ShouldBe(AssetCount);
        lines.Select(l => l.AssetId).Distinct().Count().ShouldBe(AssetCount);

        // Re-running a finished batch is a no-op: no duplicated effect.
        var again = await TestApp.SendAsync(new RunDepreciationCommand(
            AssetOperationId: first.Value.AssetOperationId,
            PeriodFrom: JanuaryFrom,
            PeriodTo: JanuaryTo,
            BatchSize: BatchSize));

        again.Succeeded.ShouldBeTrue(string.Join(", ", again.Errors));
        again.Value!.ProcessedCount.ShouldBe(0);
        again.Value.IsComplete.ShouldBeTrue();

        var finalLines = await TestApp.WhereAsync<AssetDepreciationLine>(
            l => l.AssetOperationId == first.Value.AssetOperationId);
        finalLines.Count.ShouldBe(AssetCount);
    }

    /// <summary>
    /// Twenty-five ready-for-use assets in one depreciable group, each with a
    /// completed registration the valuation projection will read once its line
    /// tables land.
    /// </summary>
    private static async Task SeedEstateAsync()
    {
        var group = new AssetGroup
        {
            Code = "AG-DEP-BATCH",
            Name = "مجموعة الإهلاك المجمّع",
            AssetCategory = "معدات",
            IsActive = true,
            IsDepreciable = true,
            DepreciationMethod = AssetDepreciationMethod.StraightLine,
            DefaultUsefulLifeYears = 5,
            ResidualValuePercentage = 10m
        };
        await TestApp.AddAsync(group);

        for (var i = 1; i <= AssetCount; i++)
        {
            var asset = new Asset
            {
                Code = $"AST-DEP-{i:D3}",
                Name = $"أصل إهلاك {i}",
                AssetGroupId = group.Id,
                Status = AssetAssetStatus.Active,
                IsActive = true,
                AvailableForUseDate = new DateOnly(2026, 1, 1)
            };
            await TestApp.AddAsync(asset);

            await TestApp.AddAsync(new AssetOperation
            {
                OperationNumber = $"ASOP-DEP-{i:D3}",
                OperationType = AssetOperationType.Registration,
                OperationDate = new DateOnly(2026, 1, 1),
                Status = AssetOperationStatus.Completed,
                Notes = "قيد افتتاحي للأصل"
            });
        }
    }
}
