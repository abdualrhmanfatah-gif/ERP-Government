using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Assets.Queries.GetAssetHistory;

/// <summary>One operation in an asset's history, with its reversal relationship.</summary>
public record AssetHistoryEntryResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    DateOnly OperationDate,
    AssetOperationStatus Status,
    bool IsReversal,
    int? ReversalOfOperationId,
    string? Reason);

/// <summary>
/// FR-110: every operation that touched the asset — including both sides of a
/// reversal — as of any date, with the asset never erased for being reversed.
/// </summary>
/// <remarks>
/// The base set comes from the line tables (the reversal document itself carries no
/// line rows), then the set is closed under <c>ReversalOfOperationId</c> in both
/// directions, so an original and its reversal appear together even though only the
/// original names the asset.
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetsView)]
public record GetAssetHistoryQuery(
    int AssetId,
    DateOnly? AsOf = null) : IRequest<Result<List<AssetHistoryEntryResponse>>>;

public class GetAssetHistoryQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetAssetHistoryQuery, Result<List<AssetHistoryEntryResponse>>>
{
    public async Task<Result<List<AssetHistoryEntryResponse>>> Handle(
        GetAssetHistoryQuery request, CancellationToken ct)
    {
        if (!await context.Assets.AnyAsync(a => a.Id == request.AssetId, ct))
            return Result<List<AssetHistoryEntryResponse>>.Failure(
                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                "الأصل غير موجود", nameof(GetAssetHistoryQuery.AssetId));

        var touched = await AssetOperationScope.OperationIdsTouchingAsync(
            context, [request.AssetId], ct);

        var operations = new List<AssetOperation>();

        if (touched.Count > 0)
        {
            var paired = await context.AssetOperations
                .Where(o => o.ReversalOfOperationId != null)
                .Select(o => new { Id = o.Id, OriginalId = o.ReversalOfOperationId!.Value })
                .ToListAsync(ct);

            var ids = touched
                .Concat(paired
                    .Where(x => touched.Contains(x.Id) || touched.Contains(x.OriginalId))
                    .SelectMany(x => new[] { x.Id, x.OriginalId }))
                .Distinct()
                .ToList();

            operations = await context.AssetOperations
                .Where(o => ids.Contains(o.Id))
                .Where(o => request.AsOf == null || o.OperationDate <= request.AsOf)
                .OrderByDescending(o => o.OperationDate)
                .ThenByDescending(o => o.Id)
                .ToListAsync(ct);
        }

        var entries = operations
            .Select(o => new AssetHistoryEntryResponse(
                o.Id,
                o.OperationNumber,
                o.OperationType,
                o.OperationDate,
                o.Status,
                o.ReversalOfOperationId is not null,
                o.ReversalOfOperationId,
                o.Reason))
            .ToList();

        return Result<List<AssetHistoryEntryResponse>>.Success(entries);
    }
}

public class GetAssetHistoryQueryValidator : AbstractValidator<GetAssetHistoryQuery>
{
    public GetAssetHistoryQueryValidator()
    {
        RuleFor(x => x.AssetId)
            .GreaterThan(0).WithMessage("رقم الأصل مطلوب");
    }
}
