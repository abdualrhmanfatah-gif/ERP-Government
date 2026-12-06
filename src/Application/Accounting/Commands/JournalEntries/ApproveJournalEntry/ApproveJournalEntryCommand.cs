using System.Security.Cryptography;
using System.Text;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Accounting.Enums;

namespace ERP_Government.Application.Accounting.Commands.JournalEntries.ApproveJournalEntry;

[Authorize(Policy = PermissionCodes.JournalEntriesApprove)]
public class ApproveJournalEntryCommand : IRequest<Result>
{
    public int Id { get; init; }
    public byte[] RowVersion { get; init; } = [];
}

public class ApproveJournalEntryCommandHandler(
    IApplicationDbContext context) : IRequestHandler<ApproveJournalEntryCommand, Result>
{
    public async Task<Result> Handle(
        ApproveJournalEntryCommand request,
        CancellationToken cancellationToken)
    {
        var entity = await context.JournalEntries
            .FindAsync(request.Id, cancellationToken);

        if (entity is null)
            return Result.Failure(["Journal entry not found."]);

        // Optimistic concurrency check (T021)
        if (entity.RowVersion.Length > 0 && !entity.RowVersion.SequenceEqual(request.RowVersion))
            return Result.Failure(["Conflict: journal entry was modified by another user. Reload and retry."]);

        // Validate lifecycle: only Submitted entries can be approved
        if (entity.EntryStatus != EntryStatus.Submitted)
            return Result.Failure(["Only submitted journal entries can be approved."]);

        // Compute content hash of lines at approval time (T020)
        var lines = await context.JournalEntryLines
            .Where(l => l.JournalEntryId == entity.Id)
            .OrderBy(l => l.Sequence)
            .ToListAsync(cancellationToken);

        entity.ApprovedLinesHash = ComputeLinesHash(lines);

        // Update status
        entity.EntryStatus = EntryStatus.Approved;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private static string ComputeLinesHash(List<Domain.Accounting.Entities.JournalEntryLine> lines)
    {
        var sb = new StringBuilder();
        foreach (var line in lines)
        {
            sb.Append(line.AccountId);
            sb.Append('|');
            sb.Append(line.CurrencyId);
            sb.Append('|');
            sb.Append(line.Debit);
            sb.Append('|');
            sb.Append(line.Credit);
            sb.Append('|');
            sb.Append(line.CostCenterId?.ToString() ?? "");
            sb.Append(';');
        }

        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToBase64String(hash);
    }
}

public class ApproveJournalEntryCommandValidator : AbstractValidator<ApproveJournalEntryCommand>
{
    public ApproveJournalEntryCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Invalid journal entry ID.");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("RowVersion is required for concurrency control.");
    }
}
