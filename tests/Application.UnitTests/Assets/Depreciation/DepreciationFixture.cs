using ERP_Government.Application.Assets.Depreciation.Commands.PreviewDepreciation;
using ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;
using ERP_Government.Application.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Infrastructure.Data;

namespace ERP_Government.Application.UnitTests.Assets.Depreciation;

/// <summary>
/// Shared setup for the depreciation use-case suites: the in-memory operation
/// fixture, a depreciable reference group, and a valuation service whose effects
/// the test chooses — the production loader stays empty until its line tables are
/// wired (spec 065, later pass), so tests drive <c>LoadEffectsAsync</c> through
/// the designed subclass seam.
/// </summary>
internal sealed class DepreciationFixture : IDisposable
{
    private readonly List<AssetOperationEffect> _effects = [];

    public DepreciationFixture()
    {
        Data = new AssetOperationTestData();

        Data.Group.DefaultUsefulLifeYears = 5;
        Data.Group.ResidualValuePercentage = 10m;
        Data.Group.DepreciationMethod = AssetDepreciationMethod.StraightLine;
        Data.Context.SaveChanges();

        Valuations = new StubValuationService(Data.Context, _effects);
        RunHandler = new RunDepreciationCommandHandler(Data.Context, Valuations, Data.Sequence.Object);
        PreviewHandler = new PreviewDepreciationCommandHandler(Data.Context, Valuations);
    }

    public AssetOperationTestData Data { get; }

    public StubValuationService Valuations { get; }

    public RunDepreciationCommandHandler RunHandler { get; }

    public PreviewDepreciationCommandHandler PreviewHandler { get; }

    /// <summary>Adds an active, ready-for-use asset bound to the reference group.</summary>
    public Asset Asset(string code) => Make(code, new DateOnly(2026, 1, 1), AssetAssetStatus.Active, null, null);

    /// <summary>Adds an active asset; a null ready date means it is not ready yet.</summary>
    public Asset Asset(string code, DateOnly? availableForUseDate) =>
        Make(code, availableForUseDate, AssetAssetStatus.Active, null, null);

    /// <summary>Adds a ready-for-use asset in the given lifecycle state.</summary>
    public Asset Asset(string code, AssetAssetStatus status) =>
        Make(code, new DateOnly(2026, 1, 1), status, null, null);

    /// <summary>Adds a ready-for-use asset bound to the given group.</summary>
    public Asset Asset(string code, AssetGroup group) =>
        Make(code, new DateOnly(2026, 1, 1), AssetAssetStatus.Active, group, null);

    private Asset Make(
        string code,
        DateOnly? availableForUseDate,
        AssetAssetStatus status,
        AssetGroup? group,
        int? usefulLifeYears)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            Status = status,
            IsActive = true,
            AssetGroup = group ?? Data.Group,
            AvailableForUseDate = availableForUseDate,
            UsefulLifeYears = usefulLifeYears
        };

        Data.Context.Assets.Add(asset);
        Data.Context.SaveChanges();
        return asset;
    }

    /// <summary>Adds a second group for scoping tests.</summary>
    public AssetGroup Group(string code, bool isDepreciable = true, decimal? residualPercentage = 10m)
    {
        var group = new AssetGroup
        {
            Code = code,
            Name = $"مجموعة {code}",
            AssetCategory = "أجهزة",
            IsActive = true,
            IsDepreciable = isDepreciable,
            DefaultUsefulLifeYears = 5,
            ResidualValuePercentage = residualPercentage
        };

        Data.Context.AssetGroups.Add(group);
        Data.Context.SaveChanges();
        return group;
    }

    /// <summary>Recognises the asset so the projection sees a gross amount.</summary>
    public void Register(int assetId, decimal cost, DateOnly? operationDate = null) =>
        _effects.Add(new AssetOperationEffect
        {
            AssetId = assetId,
            OperationId = 10_000 + assetId,
            OperationType = AssetOperationType.Registration,
            Status = AssetOperationStatus.Completed,
            OperationDate = operationDate ?? new DateOnly(2026, 1, 1),
            RecognizedCost = cost,
            BaseCurrencyId = 1
        });

    /// <summary>Adds completed depreciation so the accumulated balance grows.</summary>
    public void Depreciate(int assetId, decimal amount, DateOnly? operationDate = null) =>
        _effects.Add(new AssetOperationEffect
        {
            AssetId = assetId,
            OperationId = 20_000 + assetId + _effects.Count,
            OperationType = AssetOperationType.Depreciation,
            Status = AssetOperationStatus.Completed,
            OperationDate = operationDate ?? new DateOnly(2026, 1, 31),
            DepreciationAmount = amount
        });

    public void Dispose() => Data.Dispose();

    internal sealed class StubValuationService(
        ApplicationDbContext context,
        List<AssetOperationEffect> effects) : AssetValuationService(context)
    {
        protected override Task<IReadOnlyList<AssetOperationEffect>> LoadEffectsAsync(
            IReadOnlyList<int> assetIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AssetOperationEffect>>(
                effects.Where(e => assetIds.Contains(e.AssetId)).ToList());
    }
}
