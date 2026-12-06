using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Queries.GetOperationById;

/// <summary>
/// The operation header with its derived posting indicator (FR-014b, FR-014d).
/// </summary>
/// <remarks>
/// <para>
/// The indicator is derived on read from the outbox and the ledger — never a column
/// and never a document status — so this query carries the stage/effect, the actual
/// <c>LastAttemptAt</c>, a stable error code, a safe Arabic message, and the message
/// id as trace id, and never the raw exception text (FR-014i, research D23).
/// </para>
/// <para>
/// Access is row-level: the caller must hold the read permission of <em>this</em>
/// operation's own type (FR-111, use-cases §3), which depends on the loaded row and so
/// cannot be a declarative policy. The attribute still requires an authenticated
/// caller, and the check fails closed when the permission service errors.
/// </para>
/// </remarks>
[Authorize]
public record GetOperationByIdQuery(int AssetOperationId) : IRequest<Result<OperationByIdResponse>>;

/// <summary>The header fields plus the derived indicator (contract shape, not a DTO file).</summary>
public record OperationByIdResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int? FiscalPeriodId,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? ExecutedAt,
    AssetOperationProcessingStatus Processing);

public class GetOperationByIdQueryHandler(
    IApplicationDbContext context,
    IAssetOperationPostingMessage postingMessage,
    IIdentityService identityService,
    IUser user) : IRequestHandler<GetOperationByIdQuery, Result<OperationByIdResponse>>
{
    public async Task<Result<OperationByIdResponse>> Handle(
        GetOperationByIdQuery request,
        CancellationToken cancellationToken)
    {
        var operation = await context.AssetOperations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<OperationByIdResponse>.Failure(
                ErrorCodes.Request.NotFound, ErrorCategory.NotFound,
                "أمر الأصل غير موجود",
                nameof(GetOperationByIdQuery.AssetOperationId));

        var authorization = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, operation, AssetOperationAction.View);

        if (!authorization.Succeeded)
            return Result<OperationByIdResponse>.Failure(
                authorization.Code ?? ErrorCodes.Request.Forbidden,
                authorization.Category ?? ErrorCategory.Authorization,
                authorization.Message ?? "ليس لديك صلاحية لعرض هذا النوع من العمليات");

        var processing = await postingMessage.DeriveStatusAsync(
            operation.Id, RequiredEffects(operation), cancellationToken);

        return Result<OperationByIdResponse>.Success(new OperationByIdResponse(
            operation.Id,
            operation.OperationNumber,
            operation.OperationType,
            operation.Status,
            operation.OperationDate,
            operation.FiscalPeriodId,
            operation.ApprovedAt,
            operation.ExecutedAt,
            processing));
    }

    /// <summary>
    /// The effects this operation must have confirmed. A transfer, count, or receipt
    /// posts nothing, so its indicator has no confirmation stage to look for.
    /// </summary>
    private static IReadOnlyCollection<AssetProcessingEffect> RequiredEffects(AssetOperation operation) =>
        operation.HasLedgerEffect()
            ? [AssetProcessingEffects.FromJournalEntryType(operation.RequiredEffect())]
            : [];
}
