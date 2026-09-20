using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.Parties.Common;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;

namespace ERP_Government.Application.Budgeting.Commands.BudgetItemAllocations;

[Authorize(Policy = PermissionCodes.BudgetItemAllocationsUpdate)]
public record UpdateBudgetItemAllocationCommand(
    int Id,
    decimal ProposedAmount,
    string? Remarks,
    byte[] RowVersion) : IRequest<Result>;

public class UpdateBudgetItemAllocationCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService,
    IDocumentStatusLogger statusLogger,
    IUser user) : IRequestHandler<UpdateBudgetItemAllocationCommand, Result>
{
    public async Task<Result> Handle(
        UpdateBudgetItemAllocationCommand request,
        CancellationToken cancellationToken)
    {
        if (user.Id is not int userId)
            return Result.Failure(["User identity is required for this operation."]);

        var entity = await context.BudgetItemAllocations
            .Include(x => x.Budget)
            .Include(x => x.BudgetItem)
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);

        if (entity is null)
            return Result.Failure(["المخصص غير موجود"]);

        if (entity.Budget.Status != BudgetStatus.Draft
            && entity.Budget.Status != BudgetStatus.Active
            && entity.Budget.Status != BudgetStatus.Suspended)
            return Result.Failure(["لا يمكن تعديل المخصص إلا في الموازنة المسودة أو النشطة أو المعلقة"]);

        if (!request.RowVersion.SequenceEqual(entity.RowVersion))
            return Result.Failure(["تعارض في البيانات. تم تعديل السجل من مستخدم آخر."]);

        var oldAmount = entity.ProposedAmount;
        var newAmount = request.ProposedAmount;
        var difference = newAmount - oldAmount;

        entity.ProposedAmount = newAmount;
        entity.Remarks = request.Remarks;

        await context.SaveChangesAsync(cancellationToken);

        if (difference != 0 && entity.Budget.Status == BudgetStatus.Active)
        {
            BudgetTransactionType transactionType;
            TransactionDirection direction;
            decimal amount;

            if (difference > 0)
            {
                transactionType = BudgetTransactionType.Supplement;
                direction = TransactionDirection.Increase;
                amount = difference;
            }
            else
            {
                transactionType = BudgetTransactionType.Reduction;
                direction = TransactionDirection.Decrease;
                amount = Math.Abs(difference);
            }

            var transactionNumber = await sequenceService.GenerateNextNumberAsync("BudgetTransaction", cancellationToken);

            var transaction = new BudgetTransaction
            {
                TransactionNumber = transactionNumber,
                BudgetId = entity.BudgetId,
                BudgetItemAllocationId = entity.Id,
                TransactionType = transactionType,
                TransactionDate = DateOnly.FromDateTime(DateTime.UtcNow),
                Amount = amount,
                Direction = direction,
                Description = difference > 0 ? "إضافة مخصص" : "تخفيض مخصص",
                Status = BudgetTransactionStatus.Posted,
                PostedAt = DateTimeOffset.UtcNow,
                PostedBy = userId.ToString()
            };

            context.BudgetTransactions.Add(transaction);
            await context.SaveChangesAsync(cancellationToken);

            if (entity.ApprovedAmount.HasValue)
            {
                if (difference > 0)
                    entity.ApprovedAmount += difference;
                else
                    entity.ApprovedAmount -= Math.Abs(difference);

                await context.SaveChangesAsync(cancellationToken);
            }

            await statusLogger.LogAsync(
                "budgettransactions",
                transaction.Id,
                "",
                BudgetTransactionStatus.Posted.ToString(),
                userId,
                null,
                cancellationToken);
        }

        return Result.Success();
    }
}

public class UpdateBudgetItemAllocationCommandValidator : AbstractValidator<UpdateBudgetItemAllocationCommand>
{
    public UpdateBudgetItemAllocationCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Allocation ID must be greater than 0.");

        RuleFor(x => x.ProposedAmount)
            .GreaterThanOrEqualTo(0).WithMessage("المبلغ المقترح لا يمكن أن يكون سالبًا");
    }
}
