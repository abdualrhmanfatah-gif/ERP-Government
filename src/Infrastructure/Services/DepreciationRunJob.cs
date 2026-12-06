using ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.BackgroundJobs.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ERP_Government.Infrastructure.Services;

/// <summary>
/// Drives every open depreciation run to completion one bounded batch at a time
/// (FR-116, FR-117). Each tick sends at most <see cref="MaxBatchesPerTick"/>
/// batches per run through the same <c>RunDepreciation</c> use case the API calls,
/// so resumption is the run's own line table and a batch that already landed is
/// never written twice. The command is invoked as its handler directly — the
/// background scope carries no user, so the authorization pipeline would refuse
/// it; the job itself only ever touches runs the application already opened.
/// </summary>
public class DepreciationRunJob(
    IServiceProvider serviceProvider,
    ILogger<DepreciationRunJob> logger) : IBackgroundJob
{
    /// <summary>Per run per tick: enough to finish a large estate in one pass without monopolising the job.</summary>
    private const int MaxBatchesPerTick = 50;

    public string DisplayName => "Depreciation Run Processor";

    public int TimeoutSeconds => 600;

    public BackgroundJobSchedule GetSchedule() => BackgroundJobSchedule.Interval(300);

    public BackgroundJobRetryPolicy GetRetryPolicy() => new()
    {
        MaxRetries = 3,
        BackoffSchedule =
        [
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(5)
        ]
    };

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var valuations = scope.ServiceProvider.GetRequiredService<IAssetValuationService>();
        var sequence = scope.ServiceProvider.GetRequiredService<IDocumentSequenceService>();

        // Draft, Submitted, or Approved — cancelled, reversed, and completed runs
        // carry no more batches, and the handler re-checks every one of those states.
        var runs = await context.AssetDepreciationRuns
            .Where(h => h.AssetOperation!.Status == AssetOperationStatus.Draft
                || h.AssetOperation!.Status == AssetOperationStatus.Submitted
                || h.AssetOperation!.Status == AssetOperationStatus.Approved)
            .Select(h => new { h.AssetOperationId, h.PeriodFrom, h.PeriodTo })
            .ToListAsync(cancellationToken);

        if (runs.Count == 0)
            return;

        var handler = new RunDepreciationCommandHandler(context, valuations, sequence);

        foreach (var run in runs)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            for (var batch = 1; batch <= MaxBatchesPerTick; batch++)
            {
                var result = await handler.Handle(
                    new RunDepreciationCommand(
                        AssetOperationId: run.AssetOperationId,
                        PeriodFrom: run.PeriodFrom,
                        PeriodTo: run.PeriodTo),
                    cancellationToken);

                if (!result.Succeeded)
                {
                    logger.LogWarning(
                        "Depreciation run {OperationId} refused batch {Batch}: {Code} — {Message}",
                        run.AssetOperationId, batch, result.Code, result.Message);
                    break;
                }

                if (result.Value!.IsComplete)
                {
                    logger.LogInformation(
                        "Depreciation run {OperationId} is complete: {Processed} processed, {Skipped} skipped.",
                        run.AssetOperationId, result.Value.ProcessedCount, result.Value.SkippedCount);
                    break;
                }
            }
        }
    }
}
