using System.Text;
using System.Text.RegularExpressions;
using JA_ServerForge.Assets;
using JA_ServerForge.BotManager;
using JA_ServerForge.Configuration;

namespace JA_ServerForge.MapManager;

public sealed class MapInfo
{
    /// <summary>The name used with the map command, e.g. "mp/ffa1".</summary>
    public string Name { get; init; } = "";
    public string Source { get; init; } = "";
    public string? LongName { get; set; }
    /// <summary>Game types from the map's .arena entry ("ffa duel team ctf ..."), when it has one.</summary>
    public List<string> Types { get; set; } = [];
    public int Copies { get; set; } = 1;
}

/// <summary>Finds maps the way the game does: maps/*.bsp in the search path, with names and game types from
/// scripts/*.arena (codemp/game/g_bot.c, G_LoadArenas).</summary>
public static class MapScanner
{
    public sealed record Result(List<MapInfo> Maps, List<string> Problems);

    public static Result Scan(GameFileSystem fs, CancellationToken ct = default)
    {
        var all = fs.All(p => p.StartsWith("maps/") && p.EndsWith(".bsp"), ct).ToList();
        var maps = all.GroupBy(f => f.VirtualPath).Select(g =>
        {
            var best = g.MaxBy(f => f.Priority)!;
            string name = best.VirtualPath[5..^4];
            return new MapInfo { Name = name, Source = best.SourceLabel, Copies = g.Count() };
        }).ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);

        var problems = new List<string>();
        foreach (var arena in fs.Effective(p => p.StartsWith("scripts/") && p.EndsWith(".arena"), ct))
        {
            var text = fs.ReadText(arena);
            if (text == null) continue;
            var blocks = InfoParser.ParseBlocks(text, out var err);
            foreach (var block in blocks)
            {
                if (!block.TryGetValue("map", out var map)) continue;
                if (!maps.TryGetValue(map, out var info)) continue;
                if (block.TryGetValue("longname", out var ln)) info.LongName = ln;
                if (block.TryGetValue("type", out var types)) info.Types = types.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            }
            if (err != null) problems.Add($"{arena.VirtualPath} ({arena.SourceLabel}): {err}");
        }
        problems.AddRange(fs.Problems);
        return new Result(maps.Values.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList(), problems);
    }
}

public sealed class MapCycleEntry
{
    public string Map { get; set; } = "";
    /// <summary>A g_gametype value to set before this map, or empty to keep the current one.</summary>
    public string? GameType { get; set; }
}

public enum CycleEnd { Loop, StayOnLast }

/// <summary>
/// A map rotation written with the console's own tools, as id Tech 3 servers do: each step is a cvar holding
/// "map X; set nextmap vstr next", and the game runs "vstr nextmap" when a match ends
/// (codemp/game/g_main.c, ExitLevel). Nothing here needs mod support beyond set, vstr and map.
/// Random order is not offered: the engine has no command for it.
/// </summary>
public sealed partial class MapCycle
{
    public string Name { get; set; } = "Rotation";
    /// <summary>Prefix of the step cvars; each cycle needs its own so two rotations can't clash.</summary>
    public string Prefix { get; set; } = "sf_rot";
    public List<MapCycleEntry> Entries { get; set; } = [];
    public CycleEnd End { get; set; } = CycleEnd.Loop;
    /// <summary>Index of the map the server starts on.</summary>
    public int StartIndex { get; set; }

    public List<string> Validate(ISet<string>? availableMaps)
    {
        var p = new List<string>();
        if (Entries.Count == 0) p.Add("The rotation has no maps.");
        if (!CfgSyntax.IsValidName(Prefix) || Prefix.Contains('.')) p.Add($"'{Prefix}' can't be used as a cvar prefix (letters, digits and _ only).");
        for (int i = 0; i < Entries.Count; i++)
        {
            var e = Entries[i];
            if (string.IsNullOrWhiteSpace(e.Map)) p.Add($"Step {i + 1} has no map.");
            else if (!Regex.IsMatch(e.Map, @"^[\w\-/\.]+$")) p.Add($"Step {i + 1}: '{e.Map}' isn't a valid map name.");
            else if (availableMaps != null && !availableMaps.Contains(e.Map)) p.Add($"Step {i + 1}: the map '{e.Map}' isn't installed.");
            if (!string.IsNullOrEmpty(e.GameType) && !int.TryParse(e.GameType, out _)) p.Add($"Step {i + 1}: game type '{e.GameType}' isn't a number.");
        }
        if (StartIndex < 0 || StartIndex >= Math.Max(1, Entries.Count)) p.Add("The starting map is outside the rotation.");
        return p;
    }

    private string StepName(int i) => $"{Prefix}{i + 1}";

    /// <summary>The cfg lines that define the rotation and start it.</summary>
    public List<string> ToCfgLines(bool start = true)
    {
        var lines = new List<string> { $"// Map rotation \"{Name.Replace("\"", "'")}\" (JA_ServerForge): each step loads a map and points nextmap at the next step." };
        for (int i = 0; i < Entries.Count; i++)
        {
            var e = Entries[i];
            int next = i + 1 < Entries.Count ? i + 1 : End == CycleEnd.Loop ? 0 : i;
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(e.GameType)) sb.Append($"set g_gametype {e.GameType}; ");
            sb.Append($"map {e.Map}; set nextmap vstr {StepName(next)}");
            lines.Add($"set {StepName(i)} \"{sb}\"");
        }
        if (start && Entries.Count > 0) lines.Add($"vstr {StepName(Math.Clamp(StartIndex, 0, Entries.Count - 1))}");
        return lines;
    }

    [GeneratedRegex(@"^\s*(?:set\s+g_gametype\s+(?<gt>\d+)\s*;\s*)?(?:dev)?map\s+(?<map>\S+)\s*;\s*set\s+nextmap\s+(?:""\s*)?vstr\s+(?<next>\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex StepRx();

    /// <summary>
    /// Reads a vstr rotation out of a cfg: cvars whose value is "[set g_gametype N;] map X; set nextmap vstr Y",
    /// followed from the cvar a "vstr" command starts. Returns null when the file has none.
    /// </summary>
    public static MapCycle? Import(CfgDocument doc)
    {
        var steps = new Dictionary<string, (string map, string? gt, string next)>(StringComparer.OrdinalIgnoreCase);
        string? startVar = null;
        foreach (var s in doc.Statements)
        {
            if (s.IsSetCommand && s.Tokens.Count >= 3)
            {
                var m = StepRx().Match(s.Tokens[2]);
                if (m.Success) steps[s.Tokens[1]] = (m.Groups["map"].Value, m.Groups["gt"].Success ? m.Groups["gt"].Value : null, m.Groups["next"].Value);
            }
            else if (s.Verb.Equals("vstr", StringComparison.OrdinalIgnoreCase) && s.Tokens.Count >= 2 && steps.ContainsKey(s.Tokens[1]))
                startVar ??= s.Tokens[1];
        }
        if (steps.Count == 0) return null;
        startVar ??= steps.Keys.First();
        var cycle = new MapCycle { Name = "Imported rotation" };
        var visited = new List<string>();
        // walk back from the start to find the first step of a loop that starts mid-way
        string cur = startVar;
        while (steps.ContainsKey(cur) && !visited.Contains(cur, StringComparer.OrdinalIgnoreCase))
        {
            visited.Add(cur);
            var (map, gt, next) = steps[cur];
            cycle.Entries.Add(new MapCycleEntry { Map = map, GameType = gt });
            cur = next;
        }
        cycle.End = visited.Contains(cur, StringComparer.OrdinalIgnoreCase) && !cur.Equals(visited[^1], StringComparison.OrdinalIgnoreCase) ? CycleEnd.Loop : CycleEnd.StayOnLast;
        var prefix = Regex.Match(startVar, @"^(.*?)\d+$");
        cycle.Prefix = prefix.Success && prefix.Groups[1].Value.Length > 0 ? prefix.Groups[1].Value : "sf_rot";
        return cycle;
    }
}
