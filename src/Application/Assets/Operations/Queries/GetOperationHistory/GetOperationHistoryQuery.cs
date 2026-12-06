using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Operations.Queries.GetOperationHistory;

/// <summary>
/// The approval trail of one operation, newest decision first (contracts §2.2).
/// </summary>
/// <remarks>
/// The route is gated by <c>AssetOperations.View</c>; the handler also requires the
/// loaded operation's own <c>{Type}.View</c> so a shared caller cannot read the trail
/// of a type they may not see. The trail is keyed by the shared
/// <c>ApprovalHistory.DocumentType</c> discriminator declared in
/// <see cref="AssetOperationHistory"/>.
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetOperationsView)]
public record GetOperationHistoryQuery(int AssetOperationId)
    : IRequest<Result<IReadOnlyList<OperationHistoryItemResponse>>>;

public record OperationHistoryItemResponse(
    int Id,
    int ApprovalStep,
    string Action,
    string? Decision,
    int? ApproverUserId,
    string? ApproverName,
    DateTimeOffset? DecisionAt,
    string? RequiredRole,
    string? Reason,
    string? EvaluationSnapshot);

public class GetOperationHistoryQueryHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user) : IRequestHandler<GetOperationHistoryQuery, Result<IReadOnlyList<OperationHistoryItemResponse>>>
{
    public async Task<Result<IReadOnlyList<OperationHistoryItemResponse>>> Handle(
        GetOperationHistoryQuery request,
        CancellationToken cancellationToken)
    {
        var operation = await context.AssetOperations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<IReadOnlyList<OperationHistoryItemResponse>>.Failure(
                ErrorCodes.Request.NotFound, ErrorCategory.NotFound,
                "أمر الأصل غير موجود",
                nameof(GetOperationHistoryQuery.AssetOperationId));

        var authorization = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, operation, AssetOperationAction.View);

        if (!authorization.Succeeded)
            return Result<IReadOnlyList<OperationHistoryItemResponse>>.Failure(
                authorization.Code ?? ErrorCodes.Request.Forbidden,
                authorization.Category ?? ErrorCategory.Authorization,
                authorization.Message ?? "ليس لديك صلاحية لعرض سجل هذا النوع من العمليات");

        var entries = await context.ApprovalHistory
            .AsNoTracking()
            .Where(h => h.DocumentType == AssetOperationHistory.DocumentType
                && h.DocumentId == request.AssetOperationId)
            .OrderByDescending(h => h.DecisionAt)
            .ThenByDescending(h => h.Id)
            .ToListAsync(cancellationToken);

        var approverIds = entries
            .Select(e => (int?)e.ApproverUserId)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var approvers = await context.Users
            .AsNoTracking()
            .Where(u => approverIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Login })
            .ToDictionaryAsync(u => u.Id, u => u.Login, cancellationToken);

        var items = entries
            .Select(e => new OperationHistoryItemResponse(
                e.Id,
                e.ApprovalStep,
                e.Action.ToString(),
                e.Decision,
                e.ApproverUserId,
                approvers.GetValueOrDefault(e.ApproverUserId),
                e.DecisionAt,
                e.RequiredRole,
                e.Reason,
                e.EvaluationSnapshot))
            .ToList();

        return Result<IReadOnlyList<OperationHistoryItemResponse>>.Success(items);
    }
}
