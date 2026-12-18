namespace JA_ServerForge.Configuration;

public enum ChangeKind { Added, Modified, Removed, Unchanged }

public sealed record CvarChange(string Name, ChangeKind Kind, string? OldValue, string? NewValue)
{
    public bool RequiresRestart { get; init; }
    public bool Known { get; init; } = true;
}

public sealed record ConfigDiff(IReadOnlyList<CvarChange> Cvars, IReadOnlyList<string> AddedCommands, IReadOnlyList<string> RemovedCommands)
{
    public IEnumerable<CvarChange> Changed => Cvars.Where(c => c.Kind != ChangeKind.Unchanged);

    /// <summary>Compares two versions of a cfg by what each one leaves the cvars set to, and by its other
    /// commands (exec, addbot, map, vstr ...).</summary>
    public static ConfigDiff Compare(CfgDocument? before, CfgDocument after, Func<string, bool>? isKnownCvar = null,
        Func<string, bool>? requiresRestart = null)
    {
        var oldVals = before?.EffectiveValues(isKnownCvar) ?? new(StringComparer.OrdinalIgnoreCase);
        var newVals = after.EffectiveValues(isKnownCvar);
        var list = new List<CvarChange>();
        foreach (var (name, nv) in newVals)
        {
            var kind = !oldVals.TryGetValue(name, out var ov) ? ChangeKind.Added : ov == nv ? ChangeKind.Unchanged : ChangeKind.Modified;
            list.Add(new CvarChange(name, kind, ov, nv)
            {
                RequiresRestart = requiresRestart?.Invoke(name) ?? false,
                Known = isKnownCvar?.Invoke(name) ?? true,
            });
        }
        foreach (var (name, ov) in oldVals)
            if (!newVals.ContainsKey(name))
                list.Add(new CvarChange(name, ChangeKind.Removed, ov, null) { Known = isKnownCvar?.Invoke(name) ?? true });

        var oldCmds = before?.Commands(isKnownCvar).Select(s => s.Text).ToList() ?? [];
        var newCmds = after.Commands(isKnownCvar).Select(s => s.Text).ToList();
        var added = MultisetMinus(newCmds, oldCmds);
        var removed = MultisetMinus(oldCmds, newCmds);
        return new ConfigDiff(list.OrderBy(c => c.Kind).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList(), added, removed);
    }

    private static List<string> MultisetMinus(List<string> a, List<string> b)
    {
        var counts = b.GroupBy(x => x, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var x in a)
        {
            if (counts.TryGetValue(x, out int c) && c > 0) counts[x] = c - 1;
            else result.Add(x);
        }
        return result;
    }
}
