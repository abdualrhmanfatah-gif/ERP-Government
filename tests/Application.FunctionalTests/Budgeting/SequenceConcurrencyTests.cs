using ERP_Government.Application.Budgeting.Commands.Budgets;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.CreateBudgetTransaction;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Budgeting;

[TestFixture]
public class SequenceConcurrencyTests : TestBase
{
    [Test]
    public async Task ParallelBudgetTransactionCreates_ShouldYieldDistinctNumbers()
    {
        await TestApp.RunAsAdministratorAsync();

        var budgetResult = await TestApp.SendAsync(new CreateBudgetCommand(
            "Concurrency Budget", 1, 1, 1));
        budgetResult.Succeeded.ShouldBeTrue();
        var budgetId = budgetResult.Value;

        var budget = await TestApp.FindAsync<Budget>(budgetId);
        budget!.Status = BudgetStatus.Active;
        await TestApp.AddAsync(budget);

        var item = new BudgetItem
        {
            BudgetId = budgetId,
            ItemCode = "PS-001",
            ItemName = "Test Item"
        };
        await TestApp.AddAsync(item);

        var allocation = new BudgetItemAllocation
        {
            BudgetId = budgetId,
            BudgetItemId = item.Id,
            ProposedAmount = 10000m,
            ApprovedAmount = 10000m
        };
        await TestApp.AddAsync(allocation);

        var tasks = Enumerable.Range(0, 10)
            .Select(_ => TestApp.SendAsync(new CreateBudgetTransactionCommand(
                allocation.Id, BudgetTransactionType.InitialAppropriation,
                DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
                "PO", 1, "Concurrency test")))
            .ToList();

        var results = await Task.WhenAll(tasks);

        foreach (var result in results)
        {
            result.Succeeded.ShouldBeTrue();
        }

        var ids = results.Select(r => r.Value).ToList();
        ids.Distinct().Count().ShouldBe(10, "All transaction IDs should be distinct");
    }

    [Test]
    public async Task ParallelBudgetCreates_ShouldYieldDistinctNumbers()
    {
        await TestApp.RunAsAdministratorAsync();

        var tasks = Enumerable.Range(0, 5)
            .Select(i => TestApp.SendAsync(new CreateBudgetCommand(
                $"Budget {i}", 1, 1, 1)))
            .ToList();

        var results = await Task.WhenAll(tasks);

        foreach (var result in results)
        {
            result.Succeeded.ShouldBeTrue();
        }

        var budgetIds = results.Select(r => r.Value).ToList();
        budgetIds.Distinct().Count().ShouldBe(5, "All budget IDs should be distinct");
    }
}
