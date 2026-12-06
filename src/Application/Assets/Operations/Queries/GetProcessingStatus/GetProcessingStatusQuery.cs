using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Queries.GetProcessingStatus;

/// <summary>
/// The operations whose posting is outstanding or failing — the processing monitor
/// behind FR-014b, FR-014c, FR-014d and FR-014i.
/// </summary>
/// <remarks>
/// <para>
/// Every row carries the same derived indicator <c>GetOperationById</c> returns:
/// the validated request and confirmation keys, stage/effect, the actual
/// <c>LastAttemptAt</c>, a stable <c>ErrorCode</c>, a safe Arabic <c>Message</c>, and
/// a <c>TraceId</c> equal to that message id — the raw exception text never leaves
/// the server (research D23).
/// </para>
/// <para>
/// A failed confirmation is listed even when its request is <c>Processed</c>, so an
/// operation stuck between commit and confirmation is never mistaken for a success
/// (FR-014h, use-cases §3). The monitor defaults to failed-only and orders by the
/// oldest failed attempt first; filtering by stage/effect happens after derivation
/// because the indicator is computed, never stored.
/// </para>
/// <para>
/// Gated by the same policy as re-drive: only a caller who could act on a stuck
/// operation sees the monitor, because the response is exactly what the re-drive
/// command consumes (FR-014e).
/// </para>
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetOperationsReDriveProcessing)]
public record GetProcessingStatusQuery(
    bool FailedOnly = true,
    AssetOperationType? Type = null,
    AssetProcessingStage? Stage = null,
    AssetProcessingEffect? Effect = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<ProcessingStatusItem>>;

/// <summary>One operation with its derived indicator.</summary>
public record ProcessingStatusItem(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateTimeOffset? ExecutedAt,
    AssetOperationProcessingStatus Processing);

public class GetProcessingStatusQueryHandler(
    IApplicationDbContext context,
    IAssetOperationPostingMessage postingMessage)
    : IRequestHandler<GetProcessingStatusQuery, PaginatedList<ProcessingStatusItem>>
{
    public async Task<PaginatedList<ProcessingStatusItem>> Handle(
        GetProcessingStatusQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        // Only an executed, unconfirmed operation can be outstanding: posting raises
        // the request while the status stays Approved, and confirmation is what moves
        // it to Completed (FR-014a, use-cases §2), so everything else is idle or
        // finished and cannot need intervention.
        var query = context.AssetOperations
            .AsNoTracking()
            .Where(o => o.Status == AssetOperationStatus.Approved && o.ExecutedAt != null);

        if (request.Type is { } type)
            query = query.Where(o => o.OperationType == type);

        if (request.FromDate is { } fromDate)
            query = query.Where(o => o.OperationDate >= fromDate);

        if (request.ToDate is { } toDate)
            query = query.Where(o => o.OperationDate <= toDate);

        var operations = await query
            .OrderBy(o => o.Id)
            .ToListAsync(cancellationToken);

        var candidates = new List<ProcessingStatusItem>(operations.Count);

        foreach (var operation in operations)
        {
            var processing = await postingMessage.DeriveStatusAsync(
                operation.Id, RequiredEffects(operation), cancellationToken);

            if (request.FailedOnly)
            {
                if (processing.State != AssetProcessingState.NeedsIntervention)
                    continue;
            }
            else if (processing.State is not (
                AssetProcessingState.Pending or AssetProcessingState.NeedsIntervention))
            {
                continue;
            }

            if (request.Stage is { } stage
                && !processing.Stages.Any(s => s.Stage == stage))
                continue;

            if (request.Effect is { } effect
                && !processing.Stages.Any(s => s.Effect == effect))
                continue;

            candidates.Add(new ProcessingStatusItem(
                operation.Id,
                operation.OperationNumber,
                operation.OperationType,
                operation.Status,
                operation.ExecutedAt,
                processing));
        }

        // Oldest failed attempt first; operations with no attempt yet sort last, and
        // the id breaks ties so paging is stable.
        var ordered = candidates
            .OrderBy(i => OldestFailedAttempt(i.Processing) ?? DateTimeOffset.MaxValue)
            .ThenBy(i => i.AssetOperationId)
            .ToList();

        var totalCount = ordered.Count;
        var items = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new PaginatedList<ProcessingStatusItem>(items, totalCount, page, pageSize);
    }

    private static DateTimeOffset? OldestFailedAttempt(AssetOperationProcessingStatus processing)
    {
        var attempts = processing.Stages
            .Where(s => s.State == AssetProcessingState.NeedsIntervention && s.LastAttemptAt.HasValue)
            .Select(s => s.LastAttemptAt!.Value)
            .ToList();

        return attempts.Count == 0 ? null : attempts.Min();
    }

    private static IReadOnlyCollection<AssetProcessingEffect> RequiredEffects(AssetOperation operation) =>
        operation.HasLedgerEffect()
            ? [AssetProcessingEffects.FromJournalEntryType(operation.RequiredEffect())]
            : [];
}
