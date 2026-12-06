using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Registrations.Queries.GetRegistrationById;

/// <summary>
/// The registration header with a page of its recognition lines. Lines are paged
/// because a single registration may carry the whole estate (FR-116 — page size is a
/// display concern, never a data cap).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRegistrationsView)]
public record GetRegistrationByIdQuery(
    int AssetOperationId,
    int LinePage = 1,
    int LinePageSize = 50) : IRequest<Result<PagedRegistrationDetail>>;

public record PagedRegistrationDetail(
    AssetRegistrationDetailResponse Registration,
    IReadOnlyList<AssetRegistrationLineResponse> Lines,
    int TotalLineCount,
    int LinePage,
    int LinePageSize);

public class GetRegistrationByIdQueryHandler(
    IApplicationDbContext context,
    IAssetOperationPostingMessage postingMessage) : IRequestHandler<GetRegistrationByIdQuery, Result<PagedRegistrationDetail>>
{
    public async Task<Result<PagedRegistrationDetail>> Handle(
        GetRegistrationByIdQuery request,
        CancellationToken cancellationToken)
    {
        var registration = await context.AssetRegistrations
            .Include(r => r.CounterAccount)
            .FirstOrDefaultAsync(r => r.AssetOperationId == request.AssetOperationId, cancellationToken);

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, cancellationToken);

        if (registration is null || operation is null)
            return Result<PagedRegistrationDetail>.Failure(
                ErrorCodes.Assets.RegistrationNotFound,
                ErrorCategory.NotFound,
                "عملية التسجيل غير موجودة");

        var totalLineCount = await context.AssetRegistrationLines
            .CountAsync(l => l.AssetOperationId == request.AssetOperationId, cancellationToken);

        // The total spans every line, not just the returned page.
        var totalRecognizedCost = await context.AssetRegistrationLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .SumAsync(l => (decimal?)(l.RecognizedCost ?? 0m), cancellationToken) ?? 0m;

        var lines = await context.AssetRegistrationLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .OrderBy(l => l.LineNumber)
            .Skip((request.LinePage - 1) * request.LinePageSize)
            .Take(request.LinePageSize)
            .ToListAsync(cancellationToken);

        // Every line names an asset and a document currency, so both labels come back
        // in two round trips regardless of how large the page is.
        var assetIds = lines.Select(l => l.AssetId).Distinct().ToList();
        var currencyIds = lines
            .Select(l => l.CurrencyId)
            .Distinct()
            .ToList();

        var assetCodes = assetIds.Count == 0
            ? []
            : await context.Assets
                .Where(a => assetIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.Code, cancellationToken);

        var currencyCodes = currencyIds.Count == 0
            ? []
            : await context.Currencies
                .Where(c => currencyIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Code, cancellationToken);

        var lineResponses = lines
            .Select(l => l.ToResponse(
                assetCodes.GetValueOrDefault(l.AssetId),
                currencyCodes.GetValueOrDefault(l.CurrencyId)))
            .ToList();

        var detail = new AssetRegistrationDetailResponse(
            registration.AssetOperationId,
            operation.OperationNumber,
            operation.OperationType,
            operation.Status,
            operation.OperationDate,
            registration.SourceType,
            registration.AccountingMode,
            registration.CounterAccountId,
            registration.CounterAccount?.Name,
            registration.DocumentNumber,
            operation.Notes,
            totalLineCount,
            totalRecognizedCost,
            lineResponses,
            operation.RowVersion,
            (await postingMessage.DeriveStatusAsync(
                operation.Id,
                operation.HasLedgerEffect()
                    ? [AssetProcessingEffects.FromJournalEntryType(operation.RequiredEffect())]
                    : [],
                cancellationToken)).State.ToString(),
            operation.ApprovedAt,
            operation.ExecutedAt);

        return Result<PagedRegistrationDetail>.Success(
            new PagedRegistrationDetail(
                detail, lineResponses, totalLineCount, request.LinePage, request.LinePageSize));
    }
}
