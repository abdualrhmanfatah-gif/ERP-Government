using ERP_Government.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ERP_Government.Infrastructure.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only <see cref="SaveChangesInterceptor"/> that throws at a chosen point
/// inside the production save pipeline, to prove transactional atomicity
/// (FR-014g). Registered last so earlier interceptors — including the
/// domain-events-to-outbox one — have already run when the fault fires.
/// </summary>
internal sealed class FaultInjector(Func<DbContext, bool> shouldFault) : SaveChangesInterceptor
{
    private readonly Func<DbContext, bool> _shouldFault = shouldFault;

    /// <summary>Fires on the save that inserts journal entry lines — i.e. between the entry save and the confirmation save.</summary>
    public static bool PendingJournalEntryLineInsert(DbContext context) =>
        context.ChangeTracker.Entries().Any(entry =>
            entry.State == EntityState.Added && entry.Entity is ERP_Government.Domain.Accounting.Entities.JournalEntryLine);

    /// <summary>Fires on the save that persists the outbox confirmation.</summary>
    public static bool PendingOutboxMessageInsert(DbContext context) =>
        context.ChangeTracker.Entries().Any(entry =>
            entry.State == EntityState.Added && entry.Entity is OutboxMessage);

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        FaultIfRequired(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        FaultIfRequired(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void FaultIfRequired(DbContext? context)
    {
        if (context is not null && _shouldFault(context))
        {
            throw new InvalidOperationException(
                "Injected fault while persisting changes (integration test).");
        }
    }
}
