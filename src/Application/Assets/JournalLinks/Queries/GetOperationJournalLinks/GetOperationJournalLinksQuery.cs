using ERP_Government.Application.Assets.JournalLinks.Common;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.JournalLinks.Queries.GetOperationJournalLinks;

/// <summary>
/// Every link one operation holds — the entry it produced, and every line of someone
/// else's entry it was allocated — with the shape detail each row carries (FR-091,
/// FR-092, FR-093).
/// </summary>
/// <remarks>
/// Each row says how many operations draw on the same entry, so a caller can see
/// whether that entry is shared before asking to reverse it (FR-097).
/// </remarks>
[Authorize]
public record GetOperationJournalLinksQuery(int AssetOperationId)
    : IRequest<Result<OperationJournalLinksResponse>>;

public class GetOperationJournalLinksQueryHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user) : IRequestHandler<GetOperationJournalLinksQuery, Result<OperationJournalLinksResponse>>
{
    public async Task<Result<OperationJournalLinksResponse>> Handle(
        GetOperationJournalLinksQuery request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null)
            return Result<OperationJournalLinksResponse>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "العملية غير موجودة",
                nameof(GetOperationJournalLinksQuery.AssetOperationId));

        // The route is authenticated only; the operation's own read permission depends
        // on its real type, so it is enforced here and fails closed.
        var authorization = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, operation, AssetOperationAction.View);
        if (!authorization.Succeeded)
            return Result<OperationJournalLinksResponse>.Failure(
                authorization.Code ?? ErrorCodes.Request.Forbidden,
                authorization.Category ?? ErrorCategory.Authorization,
                authorization.Message ?? "ليس لديك صلاحية لعرض قيود هذا النوع من العمليات");

        var links = await context.AssetOperationJournalEntries
            .AsNoTracking()
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .OrderBy(l => l.Id)
            .ToListAsync(ct);

        if (links.Count == 0)
            return Result<OperationJournalLinksResponse>.Success(
                new OperationJournalLinksResponse(request.AssetOperationId, [], 0m, false));

        var entryIds = links.Select(l => l.JournalEntryId).Distinct().ToList();
        var entries = await context.JournalEntries
            .AsNoTracking()
            .Where(e => entryIds.Contains(e.Id))
            .ToDictionaryAsync(
                e => e.Id,
                e => new { e.EntryNumber, e.EntryStatus },
                ct);

        var operationsPerEntry = await context.AssetOperationJournalEntries
            .AsNoTracking()
            .Where(l => entryIds.Contains(l.JournalEntryId))
            .GroupBy(l => l.JournalEntryId)
            .Select(g => new
            {
                JournalEntryId = g.Key,
                Count = g.Select(l => l.AssetOperationId).Distinct().Count()
            })
            .ToDictionaryAsync(g => g.JournalEntryId, g => g.Count, ct);

        var journalLineIds = links
            .Where(l => l.JournalEntryLineId.HasValue)
            .Select(l => l.JournalEntryLineId!.Value)
            .Distinct()
            .ToList();
        var journalLineAccounts = journalLineIds.Count == 0
            ? []
            : await context.JournalEntryLines
                .AsNoTracking()
                .Where(l => journalLineIds.Contains(l.Id))
                .Include(l => l.Account)
                .ToDictionaryAsync(l => l.Id, l => l.Account.Code, ct);

        var registrationLineIds = links
            .Where(l => l.AssetRegistrationLineId.HasValue)
            .Select(l => l.AssetRegistrationLineId!.Value)
            .Distinct()
            .ToList();
        var registrationAssets = registrationLineIds.Count == 0
            ? []
            : await context.AssetRegistrationLines
                .AsNoTracking()
                .Where(l => registrationLineIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, l => l.AssetId, ct);

        var assetIds = registrationAssets.Values.Distinct().ToList();
        var assetCodes = assetIds.Count == 0
            ? []
            : await context.Assets
                .AsNoTracking()
                .Where(a => assetIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.Code, ct);

        var items = links
            .Select(l =>
            {
                entries.TryGetValue(l.JournalEntryId, out var entry);
                operationsPerEntry.TryGetValue(l.JournalEntryId, out var operationCount);

                int? assetId = null;
                if (l.AssetRegistrationLineId is int registrationLineId
                    && registrationAssets.TryGetValue(registrationLineId, out var registrationAssetId))
                {
                    assetId = registrationAssetId;
                }

                return new JournalLinkResponse(
                    l.Id,
                    l.AssetOperationId,
                    l.JournalEntryId,
                    entry?.EntryNumber,
                    entry?.EntryStatus,
                    l.LinkPurpose,
                    l.JournalEntryType,
                    l.JournalEntryLineId,
                    l.JournalEntryLineId is long journalLineId
                        ? journalLineAccounts.GetValueOrDefault(journalLineId)
                        : null,
                    l.AssetRegistrationLineId,
                    assetId is int knownAssetId ? assetCodes.GetValueOrDefault(knownAssetId) : null,
                    l.AllocationRole,
                    l.AllocatedBaseAmount,
                    operationCount);
            })
            .ToList();

        return Result<OperationJournalLinksResponse>.Success(
            new OperationJournalLinksResponse(
                request.AssetOperationId,
                items,
                items.Sum(i => i.AllocatedBaseAmount ?? 0m),
                items.Any(i => i.OperationCountOnEntry > 1)));
    }
}
