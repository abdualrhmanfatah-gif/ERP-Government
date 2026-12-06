using ERP_Government.Application.Budgeting.Commands.Budgets;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.ApproveBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.CancelBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.CreateBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.DeleteBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.PostBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.SubmitBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.UpdateBudgetTransaction;
using ERP_Government.Application.Common.Exceptions;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Budgeting;

[TestFixture]
public class BudgetTransactionEdgeCaseTests : TestBase
{
    private int _budgetId;
    private int _budgetItemId1;
    private int _budgetItemId2;
    private int _allocationId1;
    private int _allocationId2;

    [SetUp]
    public async Task SeedTestData()
    {
        await TestApp.RunAsAdministratorAsync();

        var budgetResult = await TestApp.SendAsync(new CreateBudgetCommand(
            "Edge Case Test Budget", 1, 1, 1));
        budgetResult.Succeeded.ShouldBeTrue();
        _budgetId = budgetResult.Value;

        var budget = await TestApp.FindAsync<Budget>(_budgetId);
        budget!.Status = BudgetStatus.Active;
        await TestApp.AddAsync(budget);

        var item1 = new BudgetItem
        {
            BudgetId = _budgetId,
            ItemCode = "EC-001",
            ItemName = "Edge Case Item 1"
        };
        await TestApp.AddAsync(item1);
        _budgetItemId1 = item1.Id;

        var item2 = new BudgetItem
        {
            BudgetId = _budgetId,
            ItemCode = "EC-002",
            ItemName = "Edge Case Item 2"
        };
        await TestApp.AddAsync(item2);
        _budgetItemId2 = item2.Id;

        var allocation1 = new BudgetItemAllocation
        {
            BudgetId = _budgetId,
            BudgetItemId = item1.Id,
            ProposedAmount = 100000m,
            ApprovedAmount = 100000m
        };
        await TestApp.AddAsync(allocation1);
        _allocationId1 = allocation1.Id;

        var allocation2 = new BudgetItemAllocation
        {
            BudgetId = _budgetId,
            BudgetItemId = item2.Id,
            ProposedAmount = 100000m,
            ApprovedAmount = 100000m
        };
        await TestApp.AddAsync(allocation2);
        _allocationId2 = allocation2.Id;
    }

    [Test]
    public async Task Create_WithZeroAmount_ShouldReject()
    {
        var act = () => TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 0m, TransactionDirection.Increase,
            null, null, "Zero amount"));

        await act.ShouldThrowAsync<ValidationException>();
    }

    [Test]
    public async Task Create_WithInvalidAllocationId_ShouldReject()
    {
        var result = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            99999, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Invalid allocation"));
        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("المخصص غير موجود"));
    }

    [Test]
    public async Task Create_OnNonActiveBudget_ShouldReject()
    {
        var budgetResult = await TestApp.SendAsync(new CreateBudgetCommand(
            "Inactive Budget", 1, 1, 1));
        budgetResult.Succeeded.ShouldBeTrue();
        var inactiveBudgetId = budgetResult.Value;

        var inactiveItem = new BudgetItem
        {
            BudgetId = inactiveBudgetId,
            ItemCode = "IN-001",
            ItemName = "Inactive Budget Item"
        };
        await TestApp.AddAsync(inactiveItem);

        var inactiveAllocation = new BudgetItemAllocation
        {
            BudgetId = inactiveBudgetId,
            BudgetItemId = inactiveItem.Id,
            ProposedAmount = 1000m,
            ApprovedAmount = 1000m
        };
        await TestApp.AddAsync(inactiveAllocation);

        var result = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            inactiveAllocation.Id, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Inactive budget"));
        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("الموازنة غير مفعلة"));
    }

    [Test]
    public async Task Submit_NonDraft_ShouldReject()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Submit non-draft"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, transaction.RowVersion));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var submitAgain = await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, transaction.RowVersion));
        submitAgain.Succeeded.ShouldBeFalse();
        submitAgain.Errors.ShouldContain(e => e.Contains("Only Draft"));
    }

    [Test]
    public async Task Approve_NonSubmitted_ShouldReject()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Approve non-submitted"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var approveResult = await TestApp.SendAsync(new ApproveBudgetTransactionCommand(
            transactionId, transaction.RowVersion, null));
        approveResult.Succeeded.ShouldBeFalse();
        approveResult.Errors.ShouldContain(e => e.Contains("Only Submitted"));
    }

    [Test]
    public async Task Post_NonApproved_ShouldReject()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Post non-approved"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var postResult = await TestApp.SendAsync(new PostBudgetTransactionCommand(
            transactionId, transaction.RowVersion));
        postResult.Succeeded.ShouldBeFalse();
        postResult.Errors.ShouldContain(e => e.Contains("Only Approved"));
    }

    [Test]
    public async Task Update_NonDraft_ShouldReject()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Update non-draft"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, transaction.RowVersion));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var updateResult = await TestApp.SendAsync(new UpdateBudgetTransactionCommand(
            transactionId, null, null, null, "Updated", transaction.RowVersion));
        updateResult.Succeeded.ShouldBeFalse();
        updateResult.Errors.ShouldContain(e => e.Contains("Only Draft"));
    }

    [Test]
    public async Task Delete_NonDraft_ShouldReject()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Delete non-draft"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, transaction.RowVersion));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var deleteResult = await TestApp.SendAsync(new DeleteBudgetTransactionCommand(
            transactionId, transaction.RowVersion));
        deleteResult.Succeeded.ShouldBeFalse();
        deleteResult.Errors.ShouldContain(e => e.Contains("Only Draft"));
    }

    [Test]
    public async Task Cancel_NonSubmitted_ShouldReject()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Cancel non-submitted"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var cancelResult = await TestApp.SendAsync(new CancelBudgetTransactionCommand(
            transactionId, transaction.RowVersion, null));
        cancelResult.Succeeded.ShouldBeFalse();
        cancelResult.Errors.ShouldContain(e => e.Contains("Only Submitted"));
    }

    [Test]
    public async Task ConcurrencyConflict_Submit_ShouldReject()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Concurrency test"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var staleVersion = new byte[] { 0xFF, 0xFF, 0xFF, 0xFF };

        var submitResult = await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, staleVersion));
        submitResult.Succeeded.ShouldBeFalse();
        submitResult.Errors.ShouldContain(e => e.Contains("Concurrency"));
    }

    [Test]
    public async Task Update_Draft_ShouldUpdateDescription()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 5000m, TransactionDirection.Increase,
            null, null, "Update lines test"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var updateResult = await TestApp.SendAsync(new UpdateBudgetTransactionCommand(
            transactionId, null, null, null, "Updated description",
            transaction.RowVersion));
        updateResult.Succeeded.ShouldBeTrue();

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        transaction.Description.ShouldBe("Updated description");
    }

    [Test]
    public async Task Delete_Draft_ShouldRemoveTransaction()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 5000m, TransactionDirection.Increase,
            null, null, "Delete draft test"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var deleteResult = await TestApp.SendAsync(new DeleteBudgetTransactionCommand(
            transactionId, transaction.RowVersion));
        deleteResult.Succeeded.ShouldBeTrue();

        var deleted = await TestApp.FindAsync<BudgetTransaction>(transactionId);
        deleted.ShouldBeNull();
    }
}
