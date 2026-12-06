using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Common;

/// <summary>
/// FR-019: the source and reversal relations form a directed graph that may never
/// point at itself — neither directly nor through any number of operations.
/// </summary>
/// <remarks>
/// <para>
/// Two rules, in this order: an operation is never its own source or its own reversal,
/// and no link may make the walk from an operation return to that operation. The walk
/// reads both relations of every parent, so a ring is caught whichever of the two
/// closes it.
/// </para>
/// <para>
/// Operations of the same type are not treated specially: two separate transfers
/// linked one way are a chain, which FR-019 explicitly allows. A parent row that no
/// longer exists stops the walk instead of inventing a cycle — the foreign key is the
/// authority on whether the link itself is real.
/// </para>
/// <para>
/// Returns <c>null</c> when the proposed links are admissible, so the caller writes
/// nothing when the graph is sound; the store-aware entry point is the one every
/// command that sets a link (and the submit gate, FR-108) calls before it commits.
/// </para>
/// </remarks>
public static class OperationGraphValidator
{
    /// <summary>
    /// Validates the links an operation would carry: self-reference first, then any
    /// cycle reachable through <c>SourceOperationId</c> / <c>ReversalOfOperationId</c>.
    /// </summary>
    /// <param name="context">The store the parent links are read from.</param>
    /// <param name="operationId">The operation the links belong to.</param>
    /// <param name="sourceOperationId">The source operation it is about to claim, if any.</param>
    /// <param name="reversalOfOperationId">The operation it is about to reverse, if any.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Null when the graph stays acyclic; otherwise the refusal to record.</returns>
    public static async Task<Result?> ValidateLinksAsync(
        IApplicationDbContext context,
        int operationId,
        int? sourceOperationId,
        int? reversalOfOperationId,
        CancellationToken ct = default)
    {
        var selfReference = SelfReference(
            operationId, sourceOperationId, nameof(AssetOperation.SourceOperationId),
            reversalOfOperationId, nameof(AssetOperation.ReversalOfOperationId));
        if (selfReference is not null)
            return selfReference;

        // Breadth-first walk of both parent relations. `visited` holds the operation
        // itself first, so reaching it again — however many rows the ring spans — is
        // the cycle, and it also bounds the walk if the stored graph ever contains one.
        var visited = new HashSet<int> { operationId };
        var frontier = new Queue<int>();

        if (sourceOperationId is int source)
            frontier.Enqueue(source);
        if (reversalOfOperationId is int reversal)
            frontier.Enqueue(reversal);

        while (frontier.Count > 0)
        {
            var parentId = frontier.Dequeue();

            if (parentId == operationId)
                return Cycle();

            // Already walked: a shared parent, or a ring that does not involve this
            // operation (which its own links did not introduce).
            if (!visited.Add(parentId))
                continue;

            var parent = await context.AssetOperations
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == parentId, ct);

            if (parent is null)
                continue;

            if (parent.SourceOperationId is int grandSource)
                frontier.Enqueue(grandSource);
            if (parent.ReversalOfOperationId is int grandReversal)
                frontier.Enqueue(grandReversal);
        }

        return null;
    }

    private static Result? SelfReference(
        int operationId,
        int? sourceOperationId,
        string sourceColumn,
        int? reversalOfOperationId,
        string reversalColumn)
    {
        if (sourceOperationId == operationId)
            return Result.Failure(
                ErrorCodes.Assets.OperationSelfReference, ErrorCategory.BusinessRule,
                "لا يمكن أن تكون العملية مصدرًا لنفسها", sourceColumn);

        if (reversalOfOperationId == operationId)
            return Result.Failure(
                ErrorCodes.Assets.OperationSelfReference, ErrorCategory.BusinessRule,
                "لا يمكن أن تكون العملية معكوسة لنفسها", reversalColumn);

        return null;
    }

    private static Result Cycle() =>
        Result.Failure(
            ErrorCodes.Assets.OperationCycleDetected, ErrorCategory.BusinessRule,
            "لا يمكن أن تُكوّن علاقات المصدر والعكس حلقة بين العمليات");
}
