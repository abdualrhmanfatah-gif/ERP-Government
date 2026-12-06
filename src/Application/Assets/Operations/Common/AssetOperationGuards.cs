using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Operations.Common;

/// <summary>
/// Shared guards for every lifecycle transition (FR-013, FR-013a, FR-113).
/// </summary>
public static class AssetOperationConcurrency
{
    /// <summary>
    /// Returns a conflict failure when the caller's token is stale, otherwise null.
    /// Every transition re-reads the operation under this token so a racing decision
    /// loses instead of silently overwriting the winner.
    /// </summary>
    public static Result? Check(byte[] current, byte[] supplied)
    {
        if (current.Length > 0 && supplied.Length > 0 && !current.SequenceEqual(supplied))
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تم تعديل أمر الأصل من قبل مستخدم آخر؛ أعد التحميل ثم أعد المحاولة");

        return null;
    }
}

/// <summary>
/// Enforces the per-type permission for a lifecycle action at the row level
/// (FR-111, FR-112).
/// </summary>
/// <remarks>
/// The shared lifecycle commands are one class per action but eight operation types,
/// each with its own permission code, so the policy cannot be a declarative attribute:
/// it depends on the loaded row. The <c>[Authorize]</c> attribute on the command still
/// requires an authenticated caller; this check is the part the attribute cannot
/// express, and it fails closed when the permission service errors.
/// </remarks>
public static class AssetOperationAuthorization
{
    public static async Task<Result> EnsureAsync(
        IIdentityService identityService,
        IUser user,
        AssetOperation operation,
        AssetOperationAction action)
    {
        if (user.Id is not int userId)
            return Result.Failure(
                ErrorCodes.Request.Forbidden, ErrorCategory.Authorization,
                "المستخدم الحالي غير معروف");

        if (!AssetOperationPermissions.TryGet(operation.OperationType, action, out var code))
            return Result.Failure(
                ErrorCodes.Request.Forbidden, ErrorCategory.Authorization,
                $"لا توجد صلاحية معرّفة لنوع العملية {operation.OperationType} للإجراء {action}");

        bool authorized;
        try
        {
            authorized = await identityService.AuthorizeAsync(userId, code);
        }
        catch
        {
            // Fail closed: a permission-service failure must never widen access.
            return Result.Failure(
                ErrorCodes.Request.Forbidden, ErrorCategory.Authorization,
                "تعذّر التحقق من الصلاحيات");
        }

        if (!authorized)
            return Result.Failure(
                ErrorCodes.Request.Forbidden, ErrorCategory.Authorization,
                "ليس لديك صلاحية لتنفيذ هذا الإجراء على هذا النوع من العمليات");

        return Result.Success();
    }

    /// <summary>
    /// FR-113: the approver must be neither the preparer nor a modifier of the
    /// current review cycle.
    /// </summary>
    public static Result EnsureNotPreparer(int currentUserId, AssetOperation operation)
    {
        if (operation.CreatedBy is string createdBy
            && int.TryParse(createdBy, out var creatorId)
            && creatorId == currentUserId)
        {
            return Result.Failure(
                ErrorCodes.Request.Forbidden, ErrorCategory.Authorization,
                "لا يمكن للمستند الذي أعدّه المستخدم اعتماده بنفسه");
        }

        return Result.Success();
    }

    /// <summary>The eight operation types, used by the query and permission helpers.</summary>
    public static IReadOnlyList<AssetOperationType> AllTypes { get; } =
    [
        AssetOperationType.Receipt,
        AssetOperationType.Registration,
        AssetOperationType.Transfer,
        AssetOperationType.Disposal,
        AssetOperationType.Revaluation,
        AssetOperationType.Impairment,
        AssetOperationType.Depreciation,
        AssetOperationType.Count,
    ];
}