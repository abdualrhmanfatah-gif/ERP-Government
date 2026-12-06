using ERP_Government.Application.Assets.Impairments.Commands.AddImpairmentLine;
using ERP_Government.Application.Assets.Impairments.Commands.CreateImpairment;
using ERP_Government.Application.Assets.Impairments.Commands.ExecuteImpairment;
using ERP_Government.Application.Assets.Revaluations.Commands.AddRevaluationLine;
using ERP_Government.Application.Assets.Revaluations.Commands.CreateRevaluation;
using ERP_Government.Application.Assets.Revaluations.Commands.ExecuteRevaluation;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Infrastructure.Data;

namespace ERP_Government.Application.UnitTests.Assets;

/// <summary>
/// Shared setup for the revaluation and impairment use-case suites (US7): the
/// in-memory operation fixture, groups with the accounts a valuation posting
/// needs, and a valuation service whose effects the test chooses — the production
/// loader only learns its own blocks in T130, so history and future-depreciation
/// assertions ride this seam exactly as the depreciation suite does.
/// </summary>
internal sealed class ValuationOperationFixture : IDisposable
{
    private readonly List<AssetOperationEffect> _effects = [];

    public ValuationOperationFixture()
    {
        Data = new AssetOperationTestData();
        User = AssetOperationTestData.User(7);
        Valuations = new StubValuationService(Data.Context, _effects);

        CreateRevaluationHandler = new CreateRevaluationCommandHandler(
            Data.Context, Data.Sequence.Object);
        AddRevaluationLineHandler = new AddRevaluationLineCommandHandler(
            Data.Context, Valuations);
        ExecuteRevaluationHandler = new ExecuteRevaluationCommandHandler(Data.Context, User);

        CreateImpairmentHandler = new CreateImpairmentCommandHandler(
            Data.Context, Data.Sequence.Object);
        AddImpairmentLineHandler = new AddImpairmentLineCommandHandler(
            Data.Context, Valuations);
        ExecuteImpairmentHandler = new ExecuteImpairmentCommandHandler(
            Data.Context, Valuations, User);

        ConfigureGroupAccounts(Data.Group);

        // Every valuation execution resolves the base currency before it can ask
        // for an entry; the shared reference data carries no currencies.
        Data.Context.Currencies.Add(new Currency
        {
            Code = "SAR",
            Name = "ريال سعودي",
            IsBase = true,
            IsActive = true
        });
        Data.Context.SaveChanges();
    }

    public AssetOperationTestData Data { get; }

    public IUser User { get; }

    public StubValuationService Valuations { get; }

    public CreateRevaluationCommandHandler CreateRevaluationHandler { get; }

    public AddRevaluationLineCommandHandler AddRevaluationLineHandler { get; }

    public ExecuteRevaluationCommandHandler ExecuteRevaluationHandler { get; }

    public CreateImpairmentCommandHandler CreateImpairmentHandler { get; }

    public AddImpairmentLineCommandHandler AddImpairmentLineHandler { get; }

    public ExecuteImpairmentCommandHandler ExecuteImpairmentHandler { get; }

    /// <summary>Adds an active asset bound to the reference group (or a given one).</summary>
    public Asset Asset(string code, AssetGroup? group = null)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            Status = AssetAssetStatus.Active,
            IsActive = true,
            AssetGroup = group ?? Data.Group
        };

        Data.Context.Assets.Add(asset);
        Data.Context.SaveChanges();
        return asset;
    }

    /// <summary>Adds a second group for scoping tests.</summary>
    public AssetGroup Group(string code)
    {
        var group = new AssetGroup
        {
            Code = code,
            Name = $"مجموعة {code}",
            AssetCategory = "أجهزة",
            IsActive = true
        };

        Data.Context.AssetGroups.Add(group);
        Data.Context.SaveChanges();
        ConfigureGroupAccounts(group);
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

    /// <summary>
    /// Rice a completed impairment loss into the projection's history so a
    /// recovery's ceiling derives from the recorded facts, not the caller.
    /// </summary>
    public void Impair(int assetId, decimal amount, DateOnly? operationDate = null) =>
        _effects.Add(new AssetOperationEffect
        {
            AssetId = assetId,
            OperationId = 30_000 + assetId + _effects.Count,
            OperationType = AssetOperationType.Impairment,
            Status = AssetOperationStatus.Completed,
            OperationDate = operationDate ?? new DateOnly(2026, 1, 10),
            ImpairmentAmount = amount,
            ImpairmentAction = AssetImpairmentAction.Recognise
        });

    /// <summary>The reference group's carrying amount for a registered, depreciated asset.</summary>
    public decimal BookValue(int assetId, DateOnly? asOfDate = null) =>
        Valuations.GetValueAsync(assetId, asOfDate).GetAwaiter().GetResult().CurrentValue;

    /// <summary>Gives a group the account wiring a valuation posting needs (FR-007).</summary>
    public void ConfigureGroupAccounts(AssetGroup group)
    {
        if (group.AccumulatedDepreciationAccountId is not null)
            return;

        var accumulatedDepreciation = new Account { Code = "1610", Name = "مجمع الإهلاك" };
        var accumulatedImpairment = new Account { Code = "1620", Name = "مجمع الانخفاض" };
        var disposal = new Account { Code = "1690", Name = "حساب الاستبعاد" };
        Data.Context.Accounts.AddRange(accumulatedDepreciation, accumulatedImpairment, disposal);
        Data.Context.SaveChanges();

        group.AccumulatedDepreciationAccountId = accumulatedDepreciation.Id;
        group.AccumulatedImpairmentAccountId = accumulatedImpairment.Id;
        group.DisposalAccountId = disposal.Id;
        Data.Context.SaveChanges();
    }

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
