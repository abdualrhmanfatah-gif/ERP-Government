using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.Parties.Common;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;

namespace ERP_Government.Application.Budgeting.Commands.BudgetItemAllocations;

[Authorize(Policy = PermissionCodes.BudgetItemAllocationsCreate)]
public record CreateBudgetItemAllocationCommand(
    int BudgetId,
    int BudgetItemId,
    decimal ProposedAmount,
    string? Remarks) : IRequest<Result<int>>;

public class CreateBudgetItemAllocationCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService,
    IDocumentStatusLogger statusLogger,
    IUser user) : IRequestHandler<CreateBudgetItemAllocationCommand, Result<int>>
{
    public async Task<Result<int>> Handle(
        CreateBudgetItemAllocationCommand request,
        CancellationToken cancellationToken)
    {
        if (user.Id is not int userId)
            return Result<int>.Failure(["User identity is required for this operation."]);

        var budget = await context.Budgets
            .FirstOrDefaultAsync(x => x.Id == request.BudgetId, cancellationToken);

        if (budget is null)
            return Result<int>.Failure(["الموازنة غير موجودة"]);

        if (budget.Status != BudgetStatus.Draft
            && budget.Status != BudgetStatus.Active
            && budget.Status != BudgetStatus.Suspended)
            return Result<int>.Failure(["لا يمكن إضافة مخصصات إلا في الموازنة المسودة أو النشطة أو المعلقة"]);

        var budgetItem = await context.BudgetItems
            .FirstOrDefaultAsync(x => x.Id == request.BudgetItemId && x.BudgetId == request.BudgetId, cancellationToken);

        if (budgetItem is null)
            return Result<int>.Failure(["البند غير موجود في هذه الموازنة"]);

        if (!budgetItem.IsActive)
            return Result<int>.Failure(["البند غير نشط"]);

        var duplicateExists = await context.BudgetItemAllocations
            .AnyAsync(x => x.BudgetId == request.BudgetId && x.BudgetItemId == request.BudgetItemId, cancellationToken);

        if (duplicateExists)
            return Result<int>.Failure(["هذا البند مسجل بالفعل في الموازنة"]);

        if (budgetItem.AccountId.HasValue)
        {
            var fiscalYearId = budget.FiscalYearId;
            var sharedAccountExists = await context.BudgetItemAllocations
                .AnyAsync(x => x.BudgetId == request.BudgetId
                    && x.BudgetItemId != request.BudgetItemId
                    && x.BudgetItem.AccountId == budgetItem.AccountId
                    && x.Budget.FiscalYearId == fiscalYearId, cancellationToken);

            if (sharedAccountExists)
                return Result<int>.Failure(["الحساب مرتبط ببند آخر في هذه الموازنة"]);
        }

        var entity = new BudgetItemAllocation
        {
            BudgetId = request.BudgetId,
            BudgetItemId = request.BudgetItemId,
            ProposedAmount = request.ProposedAmount,
            ApprovedAmount = request.ProposedAmount,
            Remarks = request.Remarks,
        };

        context.BudgetItemAllocations.Add(entity);
        await context.SaveChangesAsync(cancellationToken);

        if (request.ProposedAmount > 0)
        {
            var transactionNumber = await sequenceService.GenerateNextNumberAsync("BudgetTransaction", cancellationToken);

            var transaction = new BudgetTransaction
            {
                TransactionNumber = transactionNumber,
                BudgetId = request.BudgetId,
                BudgetItemAllocationId = entity.Id,
                TransactionType = BudgetTransactionType.InitialAppropriation,
                TransactionDate = DateOnly.FromDateTime(DateTime.UtcNow),
                Amount = request.ProposedAmount,
                Direction = TransactionDirection.Increase,
                Description = "التخصيص الأولي للبند",
                Status = BudgetTransactionStatus.Posted,
                PostedAt = DateTimeOffset.UtcNow,
                PostedBy = userId.ToString()
            };

            context.BudgetTransactions.Add(transaction);
            await context.SaveChangesAsync(cancellationToken);

            await statusLogger.LogAsync(
                "budgettransactions",
                transaction.Id,
                "",
                BudgetTransactionStatus.Posted.ToString(),
                userId,
                null,
                cancellationToken);
        }

        return Result<int>.Success(entity.Id);
    }
}

public class CreateBudgetItemAllocationCommandValidator : AbstractValidator<CreateBudgetItemAllocationCommand>
{
    public CreateBudgetItemAllocationCommandValidator()
    {
        RuleFor(x => x.BudgetId)
            .GreaterThan(0).WithMessage("Budget ID must be greater than 0.");

        RuleFor(x => x.BudgetItemId)
            .GreaterThan(0).WithMessage("Budget Item ID must be greater than 0.");

        RuleFor(x => x.ProposedAmount)
            .GreaterThanOrEqualTo(0).WithMessage("المبلغ المقترح لا يمكن أن يكون سالبًا");
    }
}
