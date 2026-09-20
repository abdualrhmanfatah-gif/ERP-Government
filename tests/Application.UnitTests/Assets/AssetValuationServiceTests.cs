using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets;

[TestFixture]
public class AssetValuationServiceTests
{
    private ApplicationDbContext _context = null!;
    private AssetValuationService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _context = new ApplicationDbContext(options);
        _service = new AssetValuationService(_context);

        _context.AssetGroups.Add(new AssetGroup
        {
            Id = 1, Code = "AG-1", Name = "مجموعة",
            ResidualValuePercentage = 10m, DefaultUsefulLifeYears = 10,
            IsActive = true, IsDepreciable = true
        });

        _context.Assets.Add(new Asset
        {
            Id = 1, Code = "AST-1", Name = "أصل تجريبي",
            AssetGroupId = 1, CurrencyId = 1, OriginalValue = 10_000m,
            Status = "Active", IsActive = true
        });

        _context.FiscalYears.Add(new FiscalYear { Id = 1, Name = "2026", IsActive = true });
        _context.FiscalPeriods.Add(new FiscalPeriod
        {
            Id = 1, FiscalYearId = 1, PeriodNumber = 1, Name = "يناير",
            StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 1, 31),
            IsActive = true
        });

        _context.AssetDepreciationRuns.Add(new AssetDepreciationRun
        {
            Id = 1, RunNumber = "DR-001", FiscalYearId = 1, FiscalPeriodId = 1,
            DepreciationDate = new DateOnly(2026, 1, 31),
            Status = AssetDepreciationRunStatus.Posted
        });

        _context.DepreciationScheduleLines.Add(new DepreciationScheduleLine
        {
            Id = 1, DepreciationRunId = 1, AssetId = 1,
            FiscalYearId = 1, FiscalPeriodId = 1,
            DepreciationDate = new DateOnly(2026, 1, 31),
            Method = "StraightLine",
            OpeningAccumulatedDepreciation = 0m,
            Amount = 75m
        });

        _context.SaveChanges();
    }

    [TearDown]
    public void TearDown() => _context.Dispose();

    [Test]
    public async Task GetValueAsync_ReturnsCorrectAccumulatedDepreciation()
    {
        var valuation = await _service.GetValueAsync(1);

        valuation.AccumulatedDepreciation.ShouldBe(75m);
    }

    [Test]
    public async Task GetValueAsync_ComputesCurrentValueFromOriginalMinusDepreciation()
    {
        var valuation = await _service.GetValueAsync(1);

        valuation.CurrentValue.ShouldBe(10_000m - 75m);
    }

    [Test]
    public async Task GetValueAsync_AssetWithNoDepreciation_ReturnsOriginalValue()
    {
        _context.Assets.Add(new Asset
        {
            Id = 2, Code = "AST-2", Name = "أصل جديد",
            AssetGroupId = 1, CurrencyId = 1, OriginalValue = 5_000m,
            Status = "Active", IsActive = true
        });
        await _context.SaveChangesAsync();

        var valuation = await _service.GetValueAsync(2);

        valuation.AccumulatedDepreciation.ShouldBe(0m);
        valuation.CurrentValue.ShouldBe(5_000m);
    }

    [Test]
    public async Task GetValueAsync_DraftDepreciationNotIncluded()
    {
        _context.AssetDepreciationRuns.Add(new AssetDepreciationRun
        {
            Id = 2, RunNumber = "DR-002", FiscalYearId = 1, FiscalPeriodId = 1,
            DepreciationDate = new DateOnly(2026, 2, 28),
            Status = AssetDepreciationRunStatus.Draft
        });
        _context.DepreciationScheduleLines.Add(new DepreciationScheduleLine
        {
            Id = 2, DepreciationRunId = 2, AssetId = 1,
            FiscalYearId = 1, FiscalPeriodId = 1,
            DepreciationDate = new DateOnly(2026, 2, 28),
            Method = "StraightLine",
            OpeningAccumulatedDepreciation = 75m,
            Amount = 75m
        });
        await _context.SaveChangesAsync();

        var valuation = await _service.GetValueAsync(1);

        valuation.AccumulatedDepreciation.ShouldBe(75m);
    }

    [Test]
    public async Task GetValuesAsync_ReturnsBatchCorrectly()
    {
        _context.Assets.Add(new Asset
        {
            Id = 2, Code = "AST-2", Name = "أصل آخر",
            AssetGroupId = 1, CurrencyId = 1, OriginalValue = 5_000m,
            Status = "Active", IsActive = true
        });
        await _context.SaveChangesAsync();

        var valuations = await _service.GetValuesAsync([1, 2]);

        valuations.Count.ShouldBe(2);
        valuations[1].AccumulatedDepreciation.ShouldBe(75m);
        valuations[2].AccumulatedDepreciation.ShouldBe(0m);
    }
}
