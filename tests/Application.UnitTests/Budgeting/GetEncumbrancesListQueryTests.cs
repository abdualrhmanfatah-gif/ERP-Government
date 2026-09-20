using AutoMapper;
using ERP_Government.Application.Budgeting.Queries.Encumbrances;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Budgeting;

[TestFixture]
public class GetEncumbrancesListQueryTests
{
    private ApplicationDbContext _context = null!;
    private GetEncumbrancesListQueryHandler _handler = null!;

    private static DbContextOptions<ApplicationDbContext> NewDb() =>
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

    private static IMapper NewMapper() =>
        new MapperConfiguration(
            cfg => cfg
                .CreateMap<Encumbrance, EncumbranceListItemDto>()
                .ForMember(d => d.IsReversed, opt => opt.MapFrom(_ => false)),
            NullLoggerFactory.Instance)
        .CreateMapper();

    [SetUp]
    public void Setup()
    {
        _context = new ApplicationDbContext(NewDb());
        _handler = new GetEncumbrancesListQueryHandler(_context, NewMapper());

        _context.Budgets.AddRange(
            new Budget { Id = 1, BudgetNumber = "B-1", BudgetName = "Budget 1", EffectiveFrom = new DateOnly(2026, 1, 1) },
            new Budget { Id = 2, BudgetNumber = "B-2", BudgetName = "Budget 2", EffectiveFrom = new DateOnly(2026, 1, 1) });
        _context.BudgetItems.AddRange(
            new BudgetItem { Id = 11, BudgetId = 1, ItemCode = "I-11", ItemName = "Item 11" },
            new BudgetItem { Id = 22, BudgetId = 2, ItemCode = "I-22", ItemName = "Item 22" });

        _context.Encumbrances.AddRange(
            Encumbrance(1, EncumbranceStatus.Draft, EncumbranceType.Commitment),
            Encumbrance(2, EncumbranceStatus.Active, EncumbranceType.Commitment),
            Encumbrance(3, EncumbranceStatus.Active, EncumbranceType.Obligational),
            Encumbrance(4, EncumbranceStatus.Draft, EncumbranceType.Commitment));

        _context.EncumbranceLines.AddRange(
            Line(id: 10, encumbranceId: 1, budgetItemId: 11),
            Line(id: 20, encumbranceId: 2, budgetItemId: 11),
            Line(id: 30, encumbranceId: 3, budgetItemId: 22));
        // Encumbrance 4 intentionally has no lines.

        _context.SaveChanges();
    }

    private static Encumbrance Encumbrance(int id, EncumbranceStatus status, EncumbranceType type) =>
        new()
        {
            Id = id,
            EncumbranceNumber = $"E-{id}",
            EncumbranceType = type,
            Status = status,
            EncumbranceDate = new DateOnly(2026, 1, id),
            TotalAmount = 100m * id,
            RowVersion = [1],
        };

    private static EncumbranceLine Line(int id, int encumbranceId, int budgetItemId) =>
        new()
        {
            Id = id,
            EncumbranceId = encumbranceId,
            BudgetItemId = budgetItemId,
            Amount = 100m * encumbranceId,
        };

    [TearDown]
    public void Teardown() => _context.Dispose();

    [Test]
    public async Task Handle_NoBudgetId_ReturnsAllEncumbrances()
    {
        var result = await _handler.Handle(new GetEncumbrancesListQuery(), CancellationToken.None);

        result.Count.ShouldBe(4);
    }

    [Test]
    public async Task Handle_BudgetId_ReturnsOnlyThatBudgetsEncumbrances()
    {
        var result = await _handler.Handle(new GetEncumbrancesListQuery(BudgetId: 1), CancellationToken.None);

        result.Select(d => d.Id).OrderBy(id => id).ShouldBe(new[] { 1, 2 });
    }

    [Test]
    public async Task Handle_BudgetIdWithNoEncumbrances_ReturnsEmpty()
    {
        var result = await _handler.Handle(new GetEncumbrancesListQuery(BudgetId: 99), CancellationToken.None);

        result.ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_BudgetIdCombinedWithStatus_AppliesBothFilters()
    {
        var result = await _handler.Handle(
            new GetEncumbrancesListQuery(Status: EncumbranceStatus.Active, BudgetId: 1),
            CancellationToken.None);

        result.Select(d => d.Id).ShouldBe(new[] { 2 });
    }

    [Test]
    public async Task Handle_BudgetIdCombinedWithType_AppliesBothFilters()
    {
        var result = await _handler.Handle(
            new GetEncumbrancesListQuery(Type: EncumbranceType.Obligational, BudgetId: 2),
            CancellationToken.None);

        result.Select(d => d.Id).ShouldBe(new[] { 3 });
    }

    // Documented current semantics for cross-budget encumbrances (B1-F0.6 Phase 0A):
    // the budget filter matches when ANY line belongs to the budget, and TotalAmount
    // remains the full encumbrance amount. Whether a budget-scoped view should show
    // only the budget-attributable amount is an open business decision; no financial
    // calculation is changed until that decision is made.
    [Test]
    public async Task Handle_MixedBudgetLines_AppearInBothScopesWithFullTotal()
    {
        _context.Encumbrances.Add(Encumbrance(5, EncumbranceStatus.Draft, EncumbranceType.Commitment));
        _context.EncumbranceLines.AddRange(
            Line(id: 51, encumbranceId: 5, budgetItemId: 11),
            Line(id: 52, encumbranceId: 5, budgetItemId: 22));
        await _context.SaveChangesAsync();

        var budgetOne = await _handler.Handle(new GetEncumbrancesListQuery(BudgetId: 1), CancellationToken.None);
        var budgetTwo = await _handler.Handle(new GetEncumbrancesListQuery(BudgetId: 2), CancellationToken.None);

        var inOne = budgetOne.Single(d => d.Id == 5);
        var inTwo = budgetTwo.Single(d => d.Id == 5);
        inOne.TotalAmount.ShouldBe(500m);
        inTwo.TotalAmount.ShouldBe(500m);
    }

    [Test]
    public async Task Handle_DifferentBudgetIds_ReturnDistinctSets()
    {
        var budgetOne = await _handler.Handle(new GetEncumbrancesListQuery(BudgetId: 1), CancellationToken.None);
        var budgetTwo = await _handler.Handle(new GetEncumbrancesListQuery(BudgetId: 2), CancellationToken.None);

        budgetOne.Select(d => d.Id).OrderBy(id => id).ShouldBe(new[] { 1, 2 });
        budgetTwo.Select(d => d.Id).ShouldBe(new[] { 3 });
    }
}
