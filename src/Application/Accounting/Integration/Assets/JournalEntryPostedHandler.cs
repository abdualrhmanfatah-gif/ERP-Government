using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Accounting;

namespace ERP_Government.Application.Accounting.Integration.Assets;

/// <summary>
/// Resolves the produced-entry posting confirmation back to the operation that
/// requested it, and completes it only once every required effect of that operation
/// is confirmed (FR-014a, FR-014h, T043).
/// </summary>
/// <remarks>
/// <para>
/// The confirmation is identified by the compound key
/// <c>SourceType='AssetOperation'</c> + <c>SourceId</c> + <c>SourceAttempt</c> +
/// <c>SourceOperation</c> — <em>not</em> by aggregate id, which is shared with
/// other modules' events (research D16).
/// </para>
/// <para>
/// Confirmations are resolved through the ledger source tuple, deliberately
/// independent of the journal-link row: an entry can be committed while its link row
/// is not yet saved, and a missing link must never hide a confirmation (FR-014d).
/// </para>
/// <para>
/// A resolution counts as confirmed when it is <em>found</em> — one committed entry
/// under the tuple and exactly one confirmation message whose payload matches it —
/// and its message is not terminally failed. Waiting for its <c>Processed</c> state
/// would mean waiting for this very dispatch to end, so an operation could never
/// complete (FR-014h); but a <c>Failed</c> message means the effect is failing, and
/// the operation must stay <c>Approved</c> in that case too (FR-014a).
/// </para>
/// </remarks>
public class JournalEntryPostedHandler(
    IApplicationDbContext context,
    IAssetOperationPostingMessage postingMessage) : INotificationHandler<JournalEntryPosted>
{
    private const string SourceType = "AssetOperation";

    public async Task Handle(JournalEntryPosted notification, CancellationToken ct)
    {
        if (notification.SourceType is null
            || !string.Equals(notification.SourceType, SourceType, StringComparison.OrdinalIgnoreCase)
            || notification.SourceId is null)
        {
            return;
        }

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == notification.SourceId.Value, ct);

        if (operation is null) return;

        var reversedOriginalId = operation.ReversalOfOperationId;

        // A non-financial type completes on execution; it has no effect to confirm
        // (FR-014a).
        if (!operation.HasLedgerEffect()) return;

        // Only the Approved edge is open. Cancelled is terminal, so
        // Cancelled → Completed is unreachable whatever a late confirmation says, and
        // an already completed operation is left alone so redelivery stays idempotent
        // (FR-013d, FR-014a) — with one deliberate exception: a completed
        // <em>reversal</em> may still owe its original's displacement (R15). A crash
        // between the old separated saves left that displacement uncommitted, and the
        // redelivery below is the only place that can still finish it.
        if (operation.Status == AssetOperationStatus.Completed)
        {
            if (reversedOriginalId is null) return;
            await EnsureOriginalDisplacedAsync(context, reversedOriginalId.Value, ct);
            return;
        }

        if (operation.Status != AssetOperationStatus.Approved) return;

        var required = RequiredEffects(operation);
        var confirmations = await postingMessage.ResolveConfirmationsAsync(
            operation.Id, required, ct);

        // Every required effect must resolve as found and not terminally failed.
        // Anything else — not reached, missing, ambiguous, a payload that disagrees
        // with the entry, or a confirmation whose own delivery failed — leaves the
        // operation Approved and reports through the indicator (FR-014a, FR-014h).
        // A real dispatch always runs with its message claimed (Processing), so the
        // failed-message exclusion never blocks the legitimate completion path; it
        // only keeps a late redelivery of a Failed confirmation from completing the
        // operation.
        if (confirmations.Count == 0
            || confirmations.Any(c =>
                c.Status is null || c.Status.State == AssetProcessingState.NeedsIntervention))
        {
            return;
        }

        // R15: the completion and the displacement of the reversed original commit
        // in a single save, so the pair of states cannot tear apart across saves and
        // the confirmation's own redelivery always sees a consistent pair.
        // (FR-022a, research D21: the original is displaced only by its reversal's
        // own confirmation — never at reversal creation, so a reversal whose entry
        // failed leaves the original intact, and both documents stay visible in
        // history (FR-110).)
        operation.Status = AssetOperationStatus.Completed;
        if (reversedOriginalId is int)
        {
            var original = await context.AssetOperations
                .FirstOrDefaultAsync(o => o.Id == reversedOriginalId.Value, ct);

            if (original is not null && original.Status == AssetOperationStatus.Completed)
            {
                original.Status = AssetOperationStatus.Reversed;
            }
        }

        // FR-003 / FR-083 (asset-card lifecycle decision): completing recognition is
        // what moves the card — receipt-born and manually created cards stay Draft
        // until the operation's effect confirms, then become Registered and, once a
        // readiness date exists (the line's or the operation date as fallback),
        // Active so depreciation eligibility can see them (FR-041, FR-083). A
        // completed registration reversal returns the original's cards to Draft:
        // Status is the recognition reference, so reversing the recognition clears
        // it, while IsActive keeps whatever the card had. The completion, the
        // displacement, and the card moves commit in one save (R15) — a failed save
        // leaves the operation Approved and the confirmation's redelivery replays
        // the whole block idempotently.
        if (operation.OperationType == AssetOperationType.Registration)
        {
            if (reversedOriginalId is null)
            {
                var lines = await context.AssetRegistrationLines
                    .Where(l => l.AssetOperationId == operation.Id)
                    .Select(l => new { l.AssetId, l.AvailableForUseDate })
                    .ToListAsync(ct);

                var cardIds = lines.Select(l => l.AssetId).ToList();
                if (cardIds.Count > 0)
                {
                    var cards = await context.Assets
                        .Where(a => cardIds.Contains(a.Id)
                            && (a.Status == AssetAssetStatus.Draft
                                || a.Status == AssetAssetStatus.Registered))
                        .ToListAsync(ct);

                    foreach (var card in cards)
                    {
                        if (card.Status == AssetAssetStatus.Draft)
                        {
                            card.TransitionToRegistered();
                        }

                        card.Activate(
                            lines.First(l => l.AssetId == card.Id).AvailableForUseDate
                            ?? operation.OperationDate);
                    }
                }
            }
            else
            {
                await ReturnRegistrationCardsToDraftAsync(context, reversedOriginalId.Value, ct);
            }
        }

        await context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// A completed registration reversal returns the cards its original recognised
    /// to Draft. A card that already carries another live completed recognition
    /// keeps its Active state, and <see cref="Asset.IsActive"/> is deliberately
    /// preserved — a reversal never activates or deactivates anything, so a card
    /// deactivated administratively stays deactivated as a Draft.
    /// </summary>
    private static async Task ReturnRegistrationCardsToDraftAsync(
        IApplicationDbContext context, int originalOperationId, CancellationToken ct)
    {
        var assetIds = await context.AssetRegistrationLines
            .Where(l => l.AssetOperationId == originalOperationId)
            .Select(l => l.AssetId)
            .Distinct()
            .ToListAsync(ct);

        if (assetIds.Count == 0)
        {
            return;
        }

        var cards = await context.Assets
            .Where(a => assetIds.Contains(a.Id)
                && (a.Status == AssetAssetStatus.Active
                    || a.Status == AssetAssetStatus.Registered))
            .ToListAsync(ct);

        foreach (var card in cards)
        {
            var hasOtherLiveRecognition = await context.AssetRegistrationLines
                .AnyAsync(l => l.AssetId == card.Id
                    && l.AssetOperationId != originalOperationId
                    && context.AssetOperations.Any(o =>
                        o.Id == l.AssetOperationId
                        && o.Status == AssetOperationStatus.Completed),
                    ct);

            if (hasOtherLiveRecognition)
            {
                continue;
            }

            card.ReturnToDraft();
        }
    }

    /// <summary>
    /// R15: the redelivery of a completed reversal's confirmation — the recovery
    /// path when a crash fell between the completion and the original's displaced
    /// save. The displacement re-runs against the original's current state, so a
    /// torn pair is healed and an already displaced one is left untouched.
    /// </summary>
    private static async Task EnsureOriginalDisplacedAsync(
        IApplicationDbContext context, int reversedOriginalId, CancellationToken ct)
    {
        var original = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == reversedOriginalId, ct);

        if (original is not null && original.Status == AssetOperationStatus.Completed)
        {
            original.Status = AssetOperationStatus.Reversed;
            await context.SaveChangesAsync(ct);
        }
    }

    private static IReadOnlyCollection<AssetProcessingEffect> RequiredEffects(
        AssetOperation operation) =>
        operation.HasLedgerEffect()
            ? [AssetProcessingEffects.FromJournalEntryType(operation.RequiredEffect())]
            : [];
}
