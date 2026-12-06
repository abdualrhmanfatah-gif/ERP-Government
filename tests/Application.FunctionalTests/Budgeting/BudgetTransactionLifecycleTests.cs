using ERP_Government.Application.Budgeting.Commands.Budgets;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.ApproveBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.CancelBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.CreateBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.PostBudgetTransaction;
using ERP_Government.Application.Budgeting.Commands.BudgetTransactions.SubmitBudgetTransaction;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;
using ERP_Government.Domain.Security.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Budgeting;

[TestFixture]
public class BudgetTransactionLifecycleTests : TestBase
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
            "Lifecycle Test Budget", 1, 1, 1));
        budgetResult.Succeeded.ShouldBeTrue();
        _budgetId = budgetResult.Value;

        var budget = await TestApp.FindAsync<Budget>(_budgetId);
        budget!.Status = BudgetStatus.Active;
        await TestApp.AddAsync(budget);

        var item1 = new BudgetItem
        {
            BudgetId = _budgetId,
            ItemCode = "LC-001",
            ItemName = "Lifecycle Test Item 1"
        };
        await TestApp.AddAsync(item1);
        _budgetItemId1 = item1.Id;

        var item2 = new BudgetItem
        {
            BudgetId = _budgetId,
            ItemCode = "LC-002",
            ItemName = "Lifecycle Test Item 2"
        };
        await TestApp.AddAsync(item2);
        _budgetItemId2 = item2.Id;

        var allocation1 = new BudgetItemAllocation
        {
            BudgetId = _budgetId,
            BudgetItemId = item1.Id,
            ProposedAmount = 50000m,
            ApprovedAmount = 50000m
        };
        await TestApp.AddAsync(allocation1);
        _allocationId1 = allocation1.Id;

        var allocation2 = new BudgetItemAllocation
        {
            BudgetId = _budgetId,
            BudgetItemId = item2.Id,
            ProposedAmount = 30000m,
            ApprovedAmount = 30000m
        };
        await TestApp.AddAsync(allocation2);
        _allocationId2 = allocation2.Id;
    }

    [Test]
    public async Task FullLifecycle_DraftToPosted_ShouldCompleteWithTimestamps()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 50000m, TransactionDirection.Increase,
            "PO", 1, "Initial appropriation"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        transaction.Status.ShouldBe(BudgetTransactionStatus.Draft);
        transaction.ApprovedAt.ShouldBeNull();
        transaction.PostedAt.ShouldBeNull();

        var submitResult = await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, transaction.RowVersion));
        submitResult.Succeeded.ShouldBeTrue();

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        transaction.Status.ShouldBe(BudgetTransactionStatus.Submitted);

        var approveResult = await TestApp.SendAsync(new ApproveBudgetTransactionCommand(
            transactionId, transaction.RowVersion, null));
        approveResult.Succeeded.ShouldBeTrue();

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        transaction.Status.ShouldBe(BudgetTransactionStatus.Approved);
        transaction.ApprovedAt.ShouldNotBeNull();

        var postResult = await TestApp.SendAsync(new PostBudgetTransactionCommand(
            transactionId, transaction.RowVersion));
        postResult.Succeeded.ShouldBeTrue();

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        transaction.Status.ShouldBe(BudgetTransactionStatus.Posted);
        transaction.PostedAt.ShouldNotBeNull();
        transaction.PostedBy.ShouldNotBeNull();
        transaction.TransactionNumber.ShouldNotBeNullOrEmpty();
    }

    [Test]
    public async Task FullLifecycle_ShouldCreateApprovalHistoryForEachTransition()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 10000m, TransactionDirection.Increase,
            null, null, "Approval history test"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;

        await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, transaction.RowVersion));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        await TestApp.SendAsync(new ApproveBudgetTransactionCommand(
            transactionId, transaction.RowVersion, null));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        await TestApp.SendAsync(new PostBudgetTransactionCommand(
            transactionId, transaction.RowVersion));

        var history = await TestApp.WhereAsync<ApprovalHistory>(
            h => h.DocumentType == "BudgetTransaction" && h.DocumentId == transactionId);
        history.Count.ShouldBe(3);
        history.ShouldContain(h => h.Decision == "Draft -> Submitted");
        history.ShouldContain(h => h.Decision == "Submitted -> Approved");
        history.ShouldContain(h => h.Decision == "Approved -> Posted");
    }

    [Test]
    public async Task Cancel_FromSubmitted_ShouldTransitionToRejected()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 5000m, TransactionDirection.Increase,
            null, null, "Cancel test"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, transaction.RowVersion));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var cancelResult = await TestApp.SendAsync(new CancelBudgetTransactionCommand(
            transactionId, transaction.RowVersion, "No longer needed"));
        cancelResult.Succeeded.ShouldBeTrue();

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        transaction.Status.ShouldBe(BudgetTransactionStatus.Rejected);

        var history = await TestApp.WhereAsync<ApprovalHistory>(
            h => h.DocumentType == "BudgetTransaction"
                && h.DocumentId == transactionId
                && h.Decision == "Submitted -> Rejected");
        history.Count.ShouldBe(1);
        history[0].Reason.ShouldBe("No longer needed");
    }

    [Test]
    public async Task Post_ShouldGenerateTransactionNumber()
    {
        var createResult = await TestApp.SendAsync(new CreateBudgetTransactionCommand(
            _allocationId1, BudgetTransactionType.InitialAppropriation,
            DateOnly.FromDateTime(DateTime.UtcNow), 1000m, TransactionDirection.Increase,
            null, null, "Number test"));
        createResult.Succeeded.ShouldBeTrue();
        var transactionId = createResult.Value;

        var transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        transaction.TransactionNumber.ShouldNotBeNullOrEmpty();

        await TestApp.SendAsync(new SubmitBudgetTransactionCommand(
            transactionId, transaction.RowVersion));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        await TestApp.SendAsync(new ApproveBudgetTransactionCommand(
            transactionId, transaction.RowVersion, null));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        var originalNumber = transaction.TransactionNumber;
        await TestApp.SendAsync(new PostBudgetTransactionCommand(
            transactionId, transaction.RowVersion));

        transaction = (await TestApp.FindAsync<BudgetTransaction>(transactionId))!;
        transaction.TransactionNumber.ShouldBe(originalNumber);
    }
}
