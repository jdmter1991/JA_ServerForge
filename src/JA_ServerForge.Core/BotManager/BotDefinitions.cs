using JA_ServerForge.Assets;

namespace JA_ServerForge.BotManager;

/// <summary>A bot the game can add, read from a .bot file or botfiles/bots.txt.</summary>
public sealed class BotDefinition
{
    public string Name { get; init; } = "";
    public Dictionary<string, string> Keys { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string File { get; init; } = "";
    public string Source { get; init; } = "";
    /// <summary>True when another definition with the same name comes earlier, so the game never uses this one.</summary>
    public bool Shadowed { get; set; }

    public string? Model => Keys.GetValueOrDefault("model");
    public string? FunName => Keys.GetValueOrDefault("funname");
    public string? Personality => Keys.GetValueOrDefault("personality");
    public string? Team => Keys.GetValueOrDefault("team");
    public string? DefaultSkill => Keys.GetValueOrDefault("skill");
    public string ModelName => Model?.Split('/')[0] ?? "";
    public string Skin => Model != null && Model.Contains('/') ? Model.Split('/', 2)[1] : "default";
}

/// <summary>
/// Reads bot definitions the way the game does (codemp/game/g_bot.c, G_LoadBots): botfiles/bots.txt when
/// g_botsFile is empty, then every scripts/*.bot file, each a list of { key "value" ... } blocks.
/// When two definitions share a name, the game's lookup (G_GetBotInfoByName) takes the first one loaded.
/// </summary>
public static class BotScanner
{
    public sealed record Result(List<BotDefinition> Bots, List<string> Problems);

    public static Result Scan(GameFileSystem fs, CancellationToken ct = default)
    {
        var problems = new List<string>();
        var bots = new List<BotDefinition>();
        var files = new List<GameFile>();
        var botsTxt = fs.Effective(p => p == "botfiles/bots.txt", ct).FirstOrDefault();
        if (botsTxt != null) files.Add(botsTxt);
        // FS_GetFileList returns each name once (the highest-priority copy), in name order
        files.AddRange(fs.Effective(p => p.StartsWith("scripts/") && p.EndsWith(".bot") && p.Count(c => c == '/') == 1, ct)
            .OrderBy(f => f.VirtualPath, StringComparer.OrdinalIgnoreCase));
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            var text = fs.ReadText(f);
            if (text == null) continue;
            var blocks = InfoParser.ParseBlocks(text, out var err);
            foreach (var block in blocks)
            {
                if (!block.TryGetValue("name", out var name) || string.IsNullOrWhiteSpace(name)) continue;
                bots.Add(new BotDefinition { Name = name, Keys = block, File = f.VirtualPath, Source = f.SourceLabel });
            }
            if (err != null) problems.Add($"{f.VirtualPath} ({f.SourceLabel}): {err}");
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in bots) if (!seen.Add(b.Name)) b.Shadowed = true;
        problems.AddRange(fs.Problems);
        return new Result(bots, problems);
    }
}

/// <summary>Parses the game's info blocks ({ key value ... }), with COM_Parse's rules: // and /* */ comments,
/// quoted strings.</summary>
public static class InfoParser
{
    public static List<Dictionary<string, string>> ParseBlocks(string text, out string? error)
    {
        error = null;
        var tokens = Tokenize(text);
        var blocks = new List<Dictionary<string, string>>();
        int i = 0;
        while (i < tokens.Count)
        {
            if (tokens[i] != "{") { error ??= $"Expected '{{' but found '{tokens[i]}'"; i++; continue; }
            i++;
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (i < tokens.Count && tokens[i] != "}")
            {
                string key = tokens[i++];
                if (i >= tokens.Count || tokens[i] == "}") { error ??= $"Key '{key}' has no value"; break; }
                d[key] = tokens[i++];
            }
            if (i >= tokens.Count) error ??= "A block is missing its closing '}'";
            i++;
            blocks.Add(d);
        }
        return blocks;
    }

    public static List<string> Tokenize(string text)
    {
        var t = new List<string>();
        int i = 0, n = text.Length;
        while (i < n)
        {
            char c = text[i];
            if (c <= ' ') { i++; continue; }
            if (c == '/' && i + 1 < n && text[i + 1] == '/') { while (i < n && text[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < n && text[i + 1] == '*') { int e = text.IndexOf("*/", i + 2, StringComparison.Ordinal); i = e < 0 ? n : e + 2; continue; }
            if (c == '"')
            {
                int s = ++i;
                while (i < n && text[i] != '"') i++;
                t.Add(text[s..i]);
                i++;
                continue;
            }
            if (c is '{' or '}') { t.Add(c.ToString()); i++; continue; }
            int st = i;
            while (i < n && text[i] > ' ' && text[i] != '{' && text[i] != '}') i++;
            t.Add(text[st..i]);
        }
        return t;
    }
}
