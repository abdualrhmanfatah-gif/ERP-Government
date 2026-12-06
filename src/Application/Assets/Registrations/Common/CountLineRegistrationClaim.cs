using ERP_Government.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Registrations.Common;

/// <summary>
/// The count-line registration claim (FR-039c, R09): a pointer on the count line
/// naming the registration operation that reserved it. On SQL Server the claim is an
/// atomic conditional UPDATE — two concurrent attempts serialize on the row's write
/// lock and exactly one reserves the line. The in-memory provider has no such
/// command support, so unit tests fall back to a tracked write the row version
/// still protects.
/// </summary>
public static class CountLineRegistrationClaim
{
    private const string InMemoryProvider = "Microsoft.EntityFrameworkCore.InMemory";

    /// <summary>True when this attempt reserved the line.</summary>
    public static async Task<bool> TryClaimAsync(
        IApplicationDbContext context,
        int countLineId,
        int assetOperationId,
        CancellationToken ct)
    {
        if (context.Database.ProviderName is not { } providerName
            || providerName == InMemoryProvider)
        {
            var line = await context.AssetCountLines
                .FirstOrDefaultAsync(l => l.Id == countLineId, ct);

            if (line is null || line.AssetRegistrationOperationId is not null)
                return false;

            line.AssetRegistrationOperationId = assetOperationId;
            return true;
        }

        var claimed = await context.AssetCountLines
            .Where(l => l.Id == countLineId
                && l.AssetRegistrationOperationId == null)
            .ExecuteUpdateAsync(
                u => u.SetProperty(
                    l => l.AssetRegistrationOperationId, assetOperationId),
                ct);

        return claimed == 1;
    }

    /// <summary>
    /// Releases the claims a cancelled registration holds, so an abandoned
    /// settlement never burns the line (FR-039c).
    /// </summary>
    public static async Task ReleaseAsync(
        IApplicationDbContext context,
        int assetOperationId,
        CancellationToken ct)
    {
        if (context.Database.ProviderName is not { } providerName
            || providerName == InMemoryProvider)
        {
            var claimed = await context.AssetCountLines
                .Where(l => l.AssetRegistrationOperationId == assetOperationId)
                .ToListAsync(ct);

            foreach (var line in claimed)
            {
                line.AssetRegistrationOperationId = null;
            }

            return;
        }

        await context.AssetCountLines
            .Where(l => l.AssetRegistrationOperationId == assetOperationId)
            .ExecuteUpdateAsync(
                u => u.SetProperty(l => l.AssetRegistrationOperationId, (int?)null), ct);
    }
}
