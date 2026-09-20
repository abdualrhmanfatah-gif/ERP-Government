using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Accounting;

namespace ERP_Government.Application.Accounting.Integration.Assets;

public class JournalEntryPostedHandler(IApplicationDbContext context)
    : INotificationHandler<JournalEntryPosted>
{
    public async Task Handle(JournalEntryPosted notification, CancellationToken ct)
    {
        var runId = await context.JournalEntryLines
            .Where(l => l.JournalEntryId == notification.JournalEntryId
                     && l.DepreciationScheduleLineId != null)
            .Select(l => l.DepreciationScheduleLine!.DepreciationRunId)
            .FirstOrDefaultAsync(ct);

        if (runId == 0) return;

        var run = await context.AssetDepreciationRuns
            .FirstOrDefaultAsync(r => r.Id == runId, ct);

        if (run is null || run.Status == AssetDepreciationRunStatus.Posted) return;

        var scheduleLines = await context.DepreciationScheduleLines
            .Where(s => s.DepreciationRunId == run.Id)
            .Select(s => new { s.AssetId })
            .Distinct()
            .ToListAsync(ct);

        var assetIds = scheduleLines.Select(s => s.AssetId).ToList();
        var assets = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .ToListAsync(ct);

        foreach (var asset in assets)
        {
            asset.LastDepreciationDate = run.DepreciationDate;
        }

        run.Status = AssetDepreciationRunStatus.Posted;
        run.PostedAt = DateTimeOffset.UtcNow;
        run.PostedBy = "System";
        await context.SaveChangesAsync(ct);
    }
}
