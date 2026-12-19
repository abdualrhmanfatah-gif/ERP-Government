namespace ERP_Government.Application.Accounting.Reports.Common;

public sealed record AccountDisplayNode(int Id, int? ParentId);

public static class AccountDisplayLevel
{
    public const int Minimum = 1;
    public const int Maximum = 3;
    public const int Default = 3;

    public static int Normalize(int? level) => Math.Clamp(level ?? Default, Minimum, Maximum);

    public static Dictionary<int, int> MapToDisplayAccounts(
        IEnumerable<AccountDisplayNode> nodes,
        int displayLevel)
    {
        var accounts = nodes.ToDictionary(node => node.Id);
        var depths = GetDepths(accounts);
        var level = Normalize(displayLevel);
        var map = new Dictionary<int, int>(accounts.Count);

        foreach (var account in accounts.Values)
        {
            var displayAccount = account;
            while (depths[displayAccount.Id] > level
                   && displayAccount.ParentId is int parentId
                   && accounts.TryGetValue(parentId, out var parent))
            {
                displayAccount = parent;
            }

            map[account.Id] = displayAccount.Id;
        }

        return map;
    }

    public static HashSet<int> GetVisibleAccountIds(
        IEnumerable<AccountDisplayNode> nodes,
        int displayLevel)
    {
        var accounts = nodes.ToDictionary(node => node.Id);
        var depths = GetDepths(accounts);
        var parentIds = accounts.Values
            .Where(account => account.ParentId.HasValue)
            .Select(account => account.ParentId!.Value)
            .ToHashSet();
        var level = Normalize(displayLevel);

        return accounts.Values
            .Where(account => depths[account.Id] == level || !parentIds.Contains(account.Id))
            .Select(account => account.Id)
            .ToHashSet();
    }

    private static Dictionary<int, int> GetDepths(IReadOnlyDictionary<int, AccountDisplayNode> accounts)
    {
        var depths = new Dictionary<int, int>(accounts.Count);

        foreach (var account in accounts.Values)
        {
            if (depths.ContainsKey(account.Id))
            {
                continue;
            }

            var path = new List<int>();
            var visited = new HashSet<int>();
            var current = account;
            while (true)
            {
                if (depths.TryGetValue(current.Id, out var knownDepth))
                {
                    for (var index = path.Count - 1; index >= 0; index--)
                    {
                        knownDepth++;
                        depths[path[index]] = knownDepth;
                    }

                    break;
                }

                if (!visited.Add(current.Id))
                {
                    foreach (var id in path)
                    {
                        depths[id] = 1;
                    }

                    break;
                }

                path.Add(current.Id);
                if (current.ParentId is not int parentId || !accounts.TryGetValue(parentId, out var parent))
                {
                    var depth = 0;
                    for (var index = path.Count - 1; index >= 0; index--)
                    {
                        depth++;
                        depths[path[index]] = depth;
                    }

                    break;
                }

                current = parent;
            }
        }

        return depths;
    }
}
