using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Operations.Common;

/// <summary>
/// Per-request cache of the caller's per-type asset-operation permissions, used by the
/// shared list, review queue, generic detail, journal links, and history (DEP-036).
/// </summary>
/// <remarks>
/// <para>
/// The shared read permission authorizes the route; row filtering still depends on the
/// operation's own type. Resolving the same <c>{Type}.{Action}</c> decision once per request
/// keeps a mixed list from issuing one authorization lookup per row.
/// </para>
/// <para>
/// Every decision fails closed: an unknown user, an unmapped type/action pair, or a
/// permission-service error yields <see langword="false"/> and the row is excluded.
/// </para>
/// </remarks>
public sealed class AssetOperationAccessFilter(IIdentityService identityService, IUser user)
{
    private readonly Dictionary<(AssetOperationType Type, AssetOperationAction Action), bool> _cache = [];

    /// <summary>Whether the current caller holds the action's permission for this type.</summary>
    public async Task<bool> CanAsync(AssetOperationType type, AssetOperationAction action)
    {
        var key = (type, action);
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        var allowed = await ResolveAsync(type, action);
        _cache[key] = allowed;
        return allowed;
    }

    /// <summary>The caller's permitted types for one action, resolved and cached per request.</summary>
    public async Task<IReadOnlySet<AssetOperationType>> AllowedTypesAsync(AssetOperationAction action)
    {
        var allowed = new HashSet<AssetOperationType>();
        foreach (var type in AssetOperationAuthorization.AllTypes)
        {
            if (await CanAsync(type, action))
                allowed.Add(type);
        }

        return allowed;
    }

    private async Task<bool> ResolveAsync(AssetOperationType type, AssetOperationAction action)
    {
        if (user.Id is not int userId)
            return false;

        if (!AssetOperationPermissions.TryGet(type, action, out var code))
            return false;

        try
        {
            return await identityService.AuthorizeAsync(userId, code);
        }
        catch
        {
            // Fail closed: a permission-service failure must never widen access.
            return false;
        }
    }
}
