using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Procurement.Entities;
using ERP_Government.Domain.Procurement.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Procurement.Commands.PurchaseOrders.CreateAccrualEntry;

[Authorize(Policy = PermissionCodes.PurchaseOrdersCreateAccrual)]
public record CreatePurchaseOrderAccrualEntryCommand(
    int PurchaseOrderId,
    int ExpenseAccountId,
    int LiabilityAccountId,
    decimal Amount,
    int? CostCenterId,
    string? Narration,
    byte[] RowVersion) : IRequest<Result<int>>;

public class CreatePurchaseOrderAccrualEntryCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService,
    IUser user) : IRequestHandler<CreatePurchaseOrderAccrualEntryCommand, Result<int>>
{
    public async Task<Result<int>> Handle(
        CreatePurchaseOrderAccrualEntryCommand request,
        CancellationToken cancellationToken)
    {
        if (user.Id is not int userId)
            return Result<int>.Failure(["User identity is required for this operation."]);

        var entity = await context.PurchaseOrders
            .FindAsync(request.PurchaseOrderId, cancellationToken);

        if (entity is null)
            return Result<int>.Failure(["Purchase order not found."]);

        if (entity.Status != PurchaseOrderStatus.Approved && entity.Status != PurchaseOrderStatus.Issued)
            return Result<int>.Failure(["Only approved or issued purchase orders can have accrual entries."]);

        if (entity.AccrualJournalEntryId.HasValue)
            return Result<int>.Failure(["An accrual entry already exists for this purchase order."]);

        var expenseAccount = await context.Accounts
            .FindAsync(request.ExpenseAccountId, cancellationToken);
        if (expenseAccount is null || !expenseAccount.IsPostable || !expenseAccount.IsActive)
            return Result<int>.Failure(["Invalid expense account."]);

        var liabilityAccount = await context.Accounts
            .FindAsync(request.LiabilityAccountId, cancellationToken);
        if (liabilityAccount is null || !liabilityAccount.IsPostable || !liabilityAccount.IsActive)
            return Result<int>.Failure(["Invalid liability account."]);

        if (request.Amount <= 0)
            return Result<int>.Failure(["Amount must be greater than zero."]);

        if (entity.GrandTotal.HasValue && request.Amount > entity.GrandTotal.Value)
            return Result<int>.Failure(["Amount cannot exceed the purchase order total."]);

        if (request.ExpenseAccountId == request.LiabilityAccountId)
            return Result<int>.Failure(["Expense and liability accounts must be different."]);

        // Resolve currency
        int currencyId;
        if (!string.IsNullOrWhiteSpace(entity.CurrencyCode))
        {
            var currency = await context.Currencies
                .FirstOrDefaultAsync(c => c.Code == entity.CurrencyCode, cancellationToken);
            if (currency is null)
                return Result<int>.Failure(["Invalid currency on purchase order."]);
            currencyId = currency.Id;
        }
        else
        {
            var baseCurrency = await context.Currencies
                .FirstOrDefaultAsync(c => c.IsBase, cancellationToken);
            if (baseCurrency is null)
                return Result<int>.Failure(["No base currency configured."]);
            currencyId = baseCurrency.Id;
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var period = await context.FiscalPeriods
            .Where(p => p.IsActive && p.StartDate <= today && p.EndDate >= today)
            .FirstOrDefaultAsync(cancellationToken);

        if (period is null)
            return Result<int>.Failure(["No active fiscal period found for today."]);

        string entryNumber;
        try
        {
            entryNumber = await sequenceService.GenerateNextNumberAsync("JournalEntry", cancellationToken);
        }
        catch (DocumentSequenceException ex)
        {
            return Result<int>.Failure([ex.Message]);
        }

        var journalEntry = new JournalEntry
        {
            EntryNumber = entryNumber,
            DocumentDate = today,
            EntryStatus = EntryStatus.Draft,
            EntryType = MoveEntryType.Accrual,
            Ref = $"أمر شراء #{entity.PONumber}",
            JournalId = null,
            PeriodId = period.Id,
            FiscalYearId = period.FiscalYearId,
            IsSystemGenerated = true,
            Narration = request.Narration ?? $"قيد استحقاق — أمر شراء #{entity.PONumber}",
            Created = DateTimeOffset.UtcNow,
            CreatedBy = userId.ToString(),
            LastModified = DateTimeOffset.UtcNow,
            LastModifiedBy = userId.ToString()
        };

        context.JournalEntries.Add(journalEntry);

        journalEntry.Lines.Add(new JournalEntryLine
        {
            Sequence = 1,
            AccountId = request.ExpenseAccountId,
            Description = $"استحقاق — {entity.PONumber}",
            Debit = request.Amount,
            Credit = 0,
            CurrencyId = currencyId,
            ExchangeRate = 1,
            CostCenterId = request.CostCenterId,
            RowVersion = []
        });

        journalEntry.Lines.Add(new JournalEntryLine
        {
            Sequence = 2,
            AccountId = request.LiabilityAccountId,
            Description = $"استحقاق — {entity.PONumber}",
            Debit = 0,
            Credit = request.Amount,
            CurrencyId = currencyId,
            ExchangeRate = 1,
            CostCenterId = request.CostCenterId,
            RowVersion = []
        });

        await context.SaveChangesAsync(cancellationToken);

        entity.AccrualJournalEntryId = journalEntry.Id;
        entity.LastModified = DateTimeOffset.UtcNow;
        entity.LastModifiedBy = userId.ToString();

        await context.SaveChangesAsync(cancellationToken);

        return Result<int>.Success(journalEntry.Id);
    }
}

public class CreatePurchaseOrderAccrualEntryCommandValidator : AbstractValidator<CreatePurchaseOrderAccrualEntryCommand>
{
    public CreatePurchaseOrderAccrualEntryCommandValidator()
    {
        RuleFor(x => x.PurchaseOrderId)
            .GreaterThan(0).WithMessage("Invalid purchase order ID.");

        RuleFor(x => x.ExpenseAccountId)
            .GreaterThan(0).WithMessage("Expense account is required.");

        RuleFor(x => x.LiabilityAccountId)
            .GreaterThan(0).WithMessage("Liability account is required.");

        RuleFor(x => x.Amount)
            .GreaterThan(0).WithMessage("Amount must be greater than zero.");

        RuleFor(x => x.ExpenseAccountId)
            .NotEqual(x => x.LiabilityAccountId)
            .WithMessage("Expense and liability accounts must be different.");
    }
}