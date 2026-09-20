using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.Parties.Common;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;

namespace ERP_Government.Application.Budgeting.Commands.BudgetItemAllocations;

[Authorize(Policy = PermissionCodes.BudgetItemAllocationsDelete)]
public record DeleteBudgetItemAllocationCommand(int Id) : IRequest<Result>;

public class DeleteBudgetItemAllocationCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService,
    IDocumentStatusLogger statusLogger,
    IUser user) : IRequestHandler<DeleteBudgetItemAllocationCommand, Result>
{
    public async Task<Result> Handle(
        DeleteBudgetItemAllocationCommand request,
        CancellationToken cancellationToken)
    {
        if (user.Id is not int userId)
            return Result.Failure(["User identity is required for this operation."]);

        var entity = await context.BudgetItemAllocations
            .Include(x => x.Budget)
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);

        if (entity is null)
            return Result.Failure(["المخصص غير موجود"]);

        if (entity.Budget.Status != BudgetStatus.Draft
            && entity.Budget.Status != BudgetStatus.Active
            && entity.Budget.Status != BudgetStatus.Suspended)
            return Result.Failure(["لا يمكن حذف المخصص إلا في الموازنة المسودة أو النشطة أو المعلقة"]);

        if (entity.ApprovedAmount.HasValue && entity.ApprovedAmount > 0 && entity.Budget.Status == BudgetStatus.Active)
        {
            var transactionNumber = await sequenceService.GenerateNextNumberAsync("BudgetTransaction", cancellationToken);

            var transaction = new BudgetTransaction
            {
                TransactionNumber = transactionNumber,
                BudgetId = entity.BudgetId,
                BudgetItemAllocationId = entity.Id,
                TransactionType = BudgetTransactionType.Lapse,
                TransactionDate = DateOnly.FromDateTime(DateTime.UtcNow),
                Amount = entity.ApprovedAmount.Value,
                Direction = TransactionDirection.Decrease,
                Description = "انقضاء المخصص due to allocation deletion",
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

        context.BudgetItemAllocations.Remove(entity);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
