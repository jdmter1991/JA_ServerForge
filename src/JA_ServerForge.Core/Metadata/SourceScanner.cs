using System.Text.RegularExpressions;

namespace JA_ServerForge.Metadata;

/// <summary>
/// Builds a <see cref="CapabilityManifest"/> from an OpenJK-family source tree (OpenJK, NicJK and other forks
/// that keep OpenJK's layout). It reads:
/// <list type="bullet">
/// <item>the game module's cvar table (codemp/game/g_xcvar.h, or a classic cvarTable in g_main.c),</item>
/// <item>the server engine's Cvar_Get calls (codemp/server, codemp/qcommon),</item>
/// <item>the gametype, Force power and weapon enums,</item>
/// <item>how the game code uses each cvar, to tell booleans, bitmasks and enum values from plain numbers,</item>
/// <item>server console commands.</item>
/// </list>
/// Nothing is guessed: a cvar whose type can't be shown from the code stays <see cref="CvarType.Unknown"/>.
/// </summary>
public sealed partial class SourceScanner
{
    public string Root { get; }
    private readonly string _codemp;
    private readonly List<string> _log = [];
    public IReadOnlyList<string> Log => _log;

    public SourceScanner(string root)
    {
        Root = Path.GetFullPath(root);
        _codemp = Path.Combine(Root, "codemp");
        if (!Directory.Exists(_codemp)) throw new DirectoryNotFoundException($"No codemp folder in {Root}: this doesn't look like an OpenJK-family source tree.");
    }

    private string Rel(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    public CapabilityManifest Scan(string gameId, string displayName, ISet<string>? upstreamGameCvars = null)
    {
        var m = new CapabilityManifest
        {
            GameId = gameId,
            DisplayName = displayName,
            GeneratedUtc = DateTime.UtcNow,
            Generator = "JA_ServerForge SourceScanner",
            SourceCommit = TryReadGitHead(),
        };

        ScanEnums(m);
        ScanGameCvars(m, upstreamGameCvars);
        ScanGameRegisterCalls(m, upstreamGameCvars);
        ScanEngineCvars(m);
        InferTypes(m);
        ScanCommands(m);
        foreach (var c in m.Cvars) c.Category = Categorizer.Categorize(c.Name);
        m.Cvars = m.Cvars.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        m.InvalidateIndex();
        _log.Add($"{m.Cvars.Count} cvars, {m.Commands.Count} commands, {m.Enums.Count} enums, {m.Bitmasks.Count} bit lists.");
        return m;
    }

    private string? TryReadGitHead()
    {
        try
        {
            string git = Path.Combine(Root, ".git");
            if (File.Exists(git))
            {
                // worktree: "gitdir: <path>"
                var line = File.ReadAllText(git).Trim();
                if (line.StartsWith("gitdir:")) git = line[7..].Trim();
            }
            string head = Path.Combine(git, "HEAD");
            if (!File.Exists(head)) return null;
            string h = File.ReadAllText(head).Trim();
            if (!h.StartsWith("ref:")) return h;
            string refName = h[4..].Trim();
            string refFile = Path.Combine(git, refName);
            if (File.Exists(refFile)) return File.ReadAllText(refFile).Trim();
            // packed refs live in the common dir for worktrees
            string common = File.Exists(Path.Combine(git, "commondir")) ? Path.GetFullPath(Path.Combine(git, File.ReadAllText(Path.Combine(git, "commondir")).Trim())) : git;
            string cf = Path.Combine(common, refName);
            if (File.Exists(cf)) return File.ReadAllText(cf).Trim();
            string packed = Path.Combine(common, "packed-refs");
            if (File.Exists(packed))
                foreach (var l in File.ReadLines(packed))
                    if (l.EndsWith(" " + refName)) return l.Split(' ')[0];
        }
        catch (IOException) { }
        return null;
    }

    // ---------------------------------------------------------------- enums

    [GeneratedRegex(@"typedef\s+enum\s*(\w+)?\s*\{(?<body>.*?)\}\s*(?<name>\w+)\s*;", RegexOptions.Singleline)]
    private static partial Regex TypedefEnumRx();

    // Only gametype_t's comments name its values; the others' comments are timing or usage notes.
    private static readonly (string file, string enumName, string key, bool commentLabels)[] KnownEnums =
    [
        ("game/bg_public.h", "gametype_t", "gametype", true),
        ("qcommon/q_shared.h", "forcePowers_t", "forcepowers", false),
        ("game/bg_weapons.h", "weapon_t", "weapons", false),
    ];

    private readonly Dictionary<string, (string key, List<EnumChoice> values)> _symbolToEnum = new(StringComparer.Ordinal);

    private void ScanEnums(CapabilityManifest m)
    {
        foreach (var (file, enumName, key, commentLabels) in KnownEnums)
        {
            string path = Path.Combine(_codemp, file);
            if (!File.Exists(path)) { _log.Add($"Enum file missing: {file}"); continue; }
            string text = File.ReadAllText(path);
            foreach (Match match in TypedefEnumRx().Matches(text))
            {
                if (match.Groups["name"].Value != enumName) continue;
                var values = ParseEnumBody(match.Groups["body"].Value, out var markers);
                if (key == "weapons")
                {   // NicJK appends single player's NPC-only weapons after WP_TURRET: players can't have them, so
                    // g_weaponDisable never covers them
                    int last = values.FindIndex(v => v.Symbol == "WP_TURRET");
                    if (last >= 0) values.RemoveRange(last + 1, values.Count - last - 1);
                }
                if (!commentLabels) foreach (var v in values) v.Label = Prettify(v.Symbol!);
                m.Enums[key] = values;
                foreach (var mk in markers) _countMarkers[mk] = key;
                foreach (var v in values) _symbolToEnum[v.Symbol!] = (key, values);
                _log.Add($"Enum {enumName}: {values.Count} values from {file}");
            }
        }
    }

    private readonly Dictionary<string, string> _countMarkers = new(StringComparer.Ordinal);

    private static List<EnumChoice> ParseEnumBody(string body, out List<string> markers)
    {
        var list = new List<EnumChoice>();
        int next = 0;
        foreach (var rawLine in body.Split('\n'))
        {
            string line = rawLine.Trim();
            string comment = "";
            int ci = line.IndexOf("//", StringComparison.Ordinal);
            if (ci >= 0) { comment = line[(ci + 2)..].Trim(); line = line[..ci].Trim(); }
            line = Regex.Replace(line, @"/\*.*?\*/", "").Trim();
            foreach (var part in line.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var mm = Regex.Match(part, @"^([A-Za-z_]\w*)\s*(=\s*(-?\d+))?$");
                if (!mm.Success) continue;
                if (mm.Groups[3].Success) next = int.Parse(mm.Groups[3].Value);
                string sym = mm.Groups[1].Value;
                list.Add(new EnumChoice { Symbol = sym, Value = next.ToString(), Label = comment.Length > 0 ? Capitalize(comment) : Prettify(sym) });
                next++;
            }
        }
        // count markers such as GT_MAX_GAME_TYPE, NUM_FORCE_POWERS, WP_NUM_WEAPONS are not values
        static bool IsMarker(EnumChoice c) => c.Symbol!.Contains("MAX_") || c.Symbol!.StartsWith("NUM_") || c.Symbol!.Contains("_NUM_") || c.Symbol!.EndsWith("_FIRST") || c.Symbol!.EndsWith("_LAST");
        markers = list.Where(IsMarker).Select(c => c.Symbol!).ToList();
        list.RemoveAll(IsMarker);
        return list;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    public static string Prettify(string symbol)
    {
        int us = symbol.IndexOf('_');
        string s = us > 0 && us <= 3 ? symbol[(us + 1)..] : symbol;
        var words = s.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Length <= 2 && w != "OF" ? w : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant());
        return string.Join(' ', words);
    }

    // ---------------------------------------------------------------- game cvars

    [GeneratedRegex(@"^\s*XCVAR_DEF\s*\(\s*(?<name>\w+)\s*,\s*""(?<def>(?:[^""\\]|\\.)*)""\s*,\s*(?<upd>\w+)\s*,\s*(?<flags>[^,]+?)\s*,\s*(?<ann>\w+)\s*\)\s*(?<tail>.*)$")]
    private static partial Regex XcvarRx();

    [GeneratedRegex(@"\{\s*&\s*(?<var>\w+)\s*,\s*""(?<name>\w+)""\s*,\s*""(?<def>[^""]*)""\s*,\s*(?<flags>[A-Z_|\s0-9]+)")]
    private static partial Regex ClassicCvarTableRx();

    private void ScanGameCvars(CapabilityManifest m, ISet<string>? upstream)
    {
        string xcvar = Path.Combine(_codemp, "game", "g_xcvar.h");
        if (File.Exists(xcvar))
        {
            var lines = File.ReadAllLines(xcvar);
            var pendingComment = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                var mm = XcvarRx().Match(l);
                if (!mm.Success)
                {
                    string t = l.Trim();
                    if (t.StartsWith("//")) pendingComment.Add(t.TrimStart('/').Trim());
                    else if (t.Length == 0 || t.StartsWith('#')) pendingComment.Clear();
                    continue;
                }
                string name = mm.Groups["name"].Value;
                if (name.StartsWith("XCVAR")) continue;
                string tail = mm.Groups["tail"].Value.Trim();
                string? desc = null;
                var tailComment = tail.StartsWith("//") ? tail.TrimStart('/').Trim() : null;
                // short lines at the top of a comment block are section headers ("//JAPRO Other"), not descriptions
                var block = pendingComment.SkipWhile(c => c.Length < 25).ToList();
                if (block.Count > 0) desc = string.Join(" ", block);
                tailComment = CleanComment(tailComment);
                if (!string.IsNullOrWhiteSpace(tailComment)) desc = desc == null ? tailComment : desc + " " + tailComment;
                pendingComment.Clear();
                var info = new CvarInfo
                {
                    Name = name,
                    Default = Unescape(mm.Groups["def"].Value),
                    Flags = ParseFlags(mm.Groups["flags"].Value),
                    Module = "game",
                    Description = desc,
                    Confidence = Confidence.SourceDerived,
                    Sources = [new SourceRef { Kind = "XCVAR_DEF", File = Rel(xcvar), Line = i + 1 }],
                };
                if (desc != null) info.Notes = "The description is a comment from the source code.";
                if (upstream != null && !upstream.Contains(name)) info.Tags.Add("nicjk");
                Upsert(m, info);
            }
            _log.Add($"Game cvars from {Rel(xcvar)}");
            return;
        }
        // Classic JKA SDK layout: static cvarTable_t gameCvarTable[] in g_main.c
        string gmain = Path.Combine(_codemp, "game", "g_main.c");
        if (File.Exists(gmain))
        {
            var text = File.ReadAllLines(gmain);
            for (int i = 0; i < text.Length; i++)
            {
                var mm = ClassicCvarTableRx().Match(text[i]);
                if (!mm.Success) continue;
                Upsert(m, new CvarInfo
                {
                    Name = mm.Groups["name"].Value,
                    Default = mm.Groups["def"].Value,
                    Flags = ParseFlags(mm.Groups["flags"].Value),
                    Module = "game",
                    Confidence = Confidence.SourceDerived,
                    Sources = [new SourceRef { Kind = "cvarTable", File = Rel(gmain), Line = i + 1 }],
                });
            }
            _log.Add($"Game cvars from {Rel(gmain)} (classic cvar table)");
        }
    }

    [GeneratedRegex(@"Cvar_Register\s*\(\s*&\s*(?<var>[\w\.]+)\s*,\s*""(?<name>[\w\.]+)""\s*,\s*""(?<def>[^""]*)""\s*,\s*(?<flags>[^\)]+)\)")]
    private static partial Regex CvarRegisterRx();

    private readonly Dictionary<string, string> _gameVarToCvar = new(StringComparer.Ordinal);

    /// <summary>Game cvars registered one by one with trap->Cvar_Register outside the main table (bot cvars, for example).</summary>
    private void ScanGameRegisterCalls(CapabilityManifest m, ISet<string>? upstream)
    {
        string game = Path.Combine(_codemp, "game");
        if (!Directory.Exists(game)) return;
        int added = 0;
        foreach (var file in Directory.EnumerateFiles(game, "*.c"))
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (Match mm in CvarRegisterRx().Matches(lines[i]))
                {
                    string name = mm.Groups["name"].Value;
                    _gameVarToCvar[mm.Groups["var"].Value] = name;
                    var existing = m.Find(name);
                    if (existing != null) { existing.Sources.Add(new SourceRef { Kind = "Cvar_Register", File = Rel(file), Line = i + 1 }); continue; }
                    var info = new CvarInfo
                    {
                        Name = name, Default = mm.Groups["def"].Value, Flags = ParseFlags(mm.Groups["flags"].Value), Module = "game",
                        Confidence = Confidence.SourceDerived,
                        Sources = [new SourceRef { Kind = "Cvar_Register", File = Rel(file), Line = i + 1 }],
                    };
                    if (upstream != null && !upstream.Contains(name) && !UpstreamRegistered.Contains(name)) info.Tags.Add("nicjk");
                    Upsert(m, info);
                    added++;
                }
            }
        }
        _log.Add($"{added} more game cvars from Cvar_Register calls");
    }

    /// <summary>Names registered by Cvar_Register in the upstream tree (filled by <see cref="ReadUpstreamRegistered"/>).</summary>
    public HashSet<string> UpstreamRegistered { get; } = new(StringComparer.Ordinal);

    public void ReadUpstreamRegistered(string upstreamRoot)
    {
        string game = Path.Combine(upstreamRoot, "codemp", "game");
        if (!Directory.Exists(game)) return;
        foreach (var file in Directory.EnumerateFiles(game, "*.c"))
            foreach (Match mm in CvarRegisterRx().Matches(File.ReadAllText(file)))
                UpstreamRegistered.Add(mm.Groups["name"].Value);
    }

    /// <summary>Drops author tags ("// Niksata Edit", "//japro") that say who changed a line, not what it does.</summary>
    private static string? CleanComment(string? c)
    {
        if (c == null) return null;
        c = Regex.Replace(c, @"(//\s*)?\b(Niksata|NicJK|japro|JAPRO|JA\+\+|jk2mv|raz0r|loda)\b\s*(Edit|edit|addition|add|tweak)?\b", "", RegexOptions.IgnoreCase).Trim(' ', '/', '-', ':');
        c = Regex.Replace(c, @"^NEW:\s*", "", RegexOptions.IgnoreCase).Trim();
        return c.Length < 8 ? null : c;
    }

    private static string Unescape(string s) => s.Replace("\\\"", "\"").Replace("\\\\", "\\");

    public static List<string> ParseFlags(string expr)
    {
        var flags = new List<string>();
        foreach (Match f in Regex.Matches(expr, @"CVAR_(\w+)"))
        {
            string name = f.Groups[1].Value;
            if (name == "NONE") continue;
            if (name == "ARCHIVE_ND") { flags.Add("ARCHIVE"); flags.Add("NODEFAULT"); continue; }
            flags.Add(name);
        }
        return flags.Distinct().ToList();
    }

    // ---------------------------------------------------------------- engine cvars

    [GeneratedRegex(@"(?:(?<var>[\w\->\.\[\]]+)\s*=\s*)?Cvar_Get\s*\(\s*""(?<name>[\w\.]+)""\s*,\s*(?:""(?<def>[^""]*)""|(?<defexpr>[^,]+))\s*,\s*(?<flags>[^,\)]+)(?:\s*,\s*""(?<desc>[^""]*)"")?")]
    private static partial Regex CvarGetRx();

    private readonly Dictionary<string, string> _engineVarToCvar = new(StringComparer.Ordinal);

    private void ScanEngineCvars(CapabilityManifest m)
    {
        foreach (var dir in new[] { "server", "qcommon" })
        {
            string d = Path.Combine(_codemp, dir);
            if (!Directory.Exists(d)) continue;
            foreach (var file in Directory.EnumerateFiles(d, "*.*").Where(f => f.EndsWith(".cpp") || f.EndsWith(".c")))
            {
                var lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    foreach (Match mm in CvarGetRx().Matches(lines[i]))
                    {
                        string name = mm.Groups["name"].Value;
                        if (mm.Groups["var"].Success) _engineVarToCvar[mm.Groups["var"].Value] = name;
                        if (m.HasCvar(name) && m.Find(name)!.Module == "game") continue;
                        var existing = m.Find(name);
                        var info = existing ?? new CvarInfo { Name = name, Module = "engine", Confidence = Confidence.SourceDerived };
                        info.Default ??= mm.Groups["def"].Success ? mm.Groups["def"].Value : null;
                        if (info.Flags.Count == 0) info.Flags = ParseFlags(mm.Groups["flags"].Value);
                        if (info.Description == null && mm.Groups["desc"].Success && mm.Groups["desc"].Value.Length > 0)
                            info.Description = mm.Groups["desc"].Value;
                        info.Sources.Add(new SourceRef { Kind = "Cvar_Get", File = Rel(file), Line = i + 1 });
                        if (existing == null) Upsert(m, info);
                    }
                }
            }
        }
        _log.Add("Engine cvars from codemp/server and codemp/qcommon");
    }

    private static void Upsert(CapabilityManifest m, CvarInfo info)
    {
        var existing = m.Find(info.Name);
        if (existing != null) m.Cvars.Remove(existing);
        m.Cvars.Add(info);
        m.InvalidateIndex();
    }

    // ---------------------------------------------------------------- type inference

    private sealed record Use(string Accessor, string Before, string After, string File, int Line);

    private void InferTypes(CapabilityManifest m)
    {
        var files = new List<string>();
        foreach (var dir in new[] { "game", "server", "qcommon" })
        {
            string d = Path.Combine(_codemp, dir);
            if (Directory.Exists(d))
                files.AddRange(Directory.EnumerateFiles(d).Where(f => f.EndsWith(".c") || f.EndsWith(".cpp") || f.EndsWith(".h")));
        }
        var gameNames = m.Cvars.Where(c => c.Module == "game").Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var engineVars = _engineVarToCvar.Where(kv => Regex.IsMatch(kv.Key, @"^\w+$")).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
        var uses = new Dictionary<string, List<Use>>(StringComparer.OrdinalIgnoreCase);
        _fileLines.Clear();
        var accessRx = new Regex(@"\b(?<v>\w+)\s*(?:\.|->)\s*(?<acc>integer|value|string)\b");
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            _fileLines[Rel(file)] = lines;
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.Contains("XCVAR_DEF")) continue;
                foreach (Match mm in accessRx.Matches(l))
                {
                    string v = mm.Groups["v"].Value;
                    string? cvar = gameNames.Contains(v) && l[mm.Index..].Contains('.') ? v : _gameVarToCvar.GetValueOrDefault(v) ?? engineVars.GetValueOrDefault(v);
                    if (cvar == null) continue;
                    if (!uses.TryGetValue(cvar, out var list)) uses[cvar] = list = [];
                    list.Add(new Use(mm.Groups["acc"].Value, l[..mm.Index], l[(mm.Index + mm.Length)..], Rel(file), i + 1));
                }
            }
        }
        var bitRx = new Regex(@"^\s*&\s*\(\s*1\s*<<\s*(?<sym>[A-Z][A-Z0-9_]+)\s*\)");
        var cmpRx = new Regex(@"^\s*(?:==|!=|>=|<=|>|<)\s*(?<sym>[A-Z][A-Z0-9_]+)\b");
        foreach (var c in m.Cvars)
        {
            if (!uses.TryGetValue(c.Name, out var list) || list.Count == 0) continue;
            // bitmask over a known enum: a direct bit test, a loop over the enum, a local copy, or a function parameter
            var bitHit = list.Select(FindBitTest).FirstOrDefault(h => h != null);
            if (bitHit != null)
            {
                c.Type = CvarType.Bitmask;
                c.Bitmask = bitHit.Value.key;
                EnsureBitmask(m, bitHit.Value.key);
                c.Sources.Add(bitHit.Value.evidence);
                continue;
            }
            var cmp = list.Select(u => cmpRx.Match(u.After)).FirstOrDefault(x => x.Success && _symbolToEnum.ContainsKey(x.Groups["sym"].Value));
            if (cmp != null && !list.Any(u => u.Accessor == "value"))
            {
                var (key, values) = _symbolToEnum[cmp.Groups["sym"].Value];
                c.Type = CvarType.Enum;
                c.Choices = values.Select(v => new EnumChoice { Value = v.Value, Label = v.Label, Symbol = v.Symbol }).ToList();
                var u = list.First(x => cmpRx.IsMatch(x.After));
                c.Sources.Add(new SourceRef { Kind = $"compared with {cmp.Groups["sym"].Value} ({key})", File = u.File, Line = u.Line });
                continue;
            }
            bool anyValue = list.Any(u => u.Accessor == "value");
            bool anyInt = list.Any(u => u.Accessor == "integer");
            bool anyString = list.Any(u => u.Accessor == "string");
            if (anyValue) c.Type = CvarType.Float;
            else if (anyInt)
            {
                bool boolDefault = c.Default is "0" or "1";
                bool allBool = list.Where(u => u.Accessor == "integer").All(IsBooleanUse);
                c.Type = boolDefault && allBool ? CvarType.Bool : CvarType.Int;
            }
            else if (anyString) c.Type = CvarType.String;
        }
    }

    private readonly Dictionary<string, string[]> _fileLines = new(StringComparer.Ordinal);

    [GeneratedRegex(@"^\s*&\s*\(\s*1\s*<<\s*(?<sym>\w+)\s*\)")]
    private static partial Regex BitTestAfterRx();

    /// <summary>Finds proof that a value is tested bit by bit against an enum, and which enum.</summary>
    private (string key, SourceRef evidence)? FindBitTest(Use u)
    {
        var lines = _fileLines.GetValueOrDefault(u.File);
        if (lines == null) return null;
        // 1/2: cvar & (1 << SYMBOL) or cvar & (1 << loopVar)
        var direct = BitTestAfterRx().Match(u.After);
        if (direct.Success)
        {
            var hit = ResolveBitOperand(direct.Groups["sym"].Value, lines, u.Line - 1, u.File);
            if (hit != null) return hit;
        }
        // 3: local = cvar.integer; ... local & (1 << X)
        var alias = Regex.Match(u.Before, @"\b(?<a>\w+)\s*=\s*$");
        if (alias.Success && u.After.TrimStart().StartsWith(';'))
        {
            var hit = ScanForBitTest(alias.Groups["a"].Value, lines, u.Line - 1, 80, u.File);
            if (hit != null) return hit;
        }
        // 4: Function( cvar.integer ) where Function(int param) tests param's bits
        var call = Regex.Match(u.Before, @"\b(?<f>[A-Za-z_]\w*)\s*\(\s*$");
        if (call.Success && u.After.TrimStart().StartsWith(')'))
        {
            string f = call.Groups["f"].Value;
            if (f is not ("if" or "while" or "switch" or "return"))
                foreach (var (file, fl) in _fileLines)
                    for (int i = 0; i < fl.Length; i++)
                    {
                        var def = Regex.Match(fl[i], @"^\s*(?:static\s+)?(?:qboolean|int|void|bool)\s+" + Regex.Escape(f) + @"\s*\(\s*(?:const\s+)?(?:int|unsigned\s+int|uint32_t)\s+(?<p>\w+)");
                        if (!def.Success) continue;
                        var hit = ScanForBitTest(def.Groups["p"].Value, fl, i, 40, file);
                        if (hit != null) return hit;
                    }
        }
        return null;
    }

    private (string key, SourceRef evidence)? ScanForBitTest(string variable, string[] lines, int from, int count, string file)
    {
        var rx = new Regex(@"\b" + Regex.Escape(variable) + @"\s*&\s*\(\s*1\s*<<\s*(?<sym>\w+)\s*\)");
        for (int i = from; i < Math.Min(lines.Length, from + count); i++)
        {
            var mm = rx.Match(lines[i]);
            if (!mm.Success) continue;
            var hit = ResolveBitOperand(mm.Groups["sym"].Value, lines, i, file);
            if (hit != null) return hit;
        }
        return null;
    }

    /// <summary>The bit operand is an enum symbol, or a loop variable bounded by an enum's count marker.</summary>
    private (string key, SourceRef evidence)? ResolveBitOperand(string operand, string[] lines, int lineIndex, string file)
    {
        if (_symbolToEnum.TryGetValue(operand, out var e))
            return (e.key, new SourceRef { Kind = $"bit test (1 << {operand})", File = file, Line = lineIndex + 1 });
        var loop = new Regex(@"for\s*\(\s*" + Regex.Escape(operand) + @"\s*=\s*\w+\s*;\s*" + Regex.Escape(operand) + @"\s*<\s*(?<marker>\w+)");
        for (int i = lineIndex; i >= Math.Max(0, lineIndex - 25); i--)
        {
            var mm = loop.Match(lines[i]);
            if (mm.Success && _countMarkers.TryGetValue(mm.Groups["marker"].Value, out var key))
                return (key, new SourceRef { Kind = $"bit test in a loop over {mm.Groups["marker"].Value}", File = file, Line = lineIndex + 1 });
        }
        return null;
    }

    private static bool IsBooleanUse(Use u)
    {
        string after = u.After.TrimStart();
        string before = u.Before.TrimEnd();
        bool afterOk = after.StartsWith(')') || after.StartsWith("&&") || after.StartsWith("||") || after.StartsWith('?');
        bool beforeOk = before.EndsWith('(') || before.EndsWith('!') || before.EndsWith("&&") || before.EndsWith("||");
        if (after.StartsWith(')') && before.EndsWith("(1 <<")) return false;
        return afterOk && beforeOk;
    }

    private static void EnsureBitmask(CapabilityManifest m, string key)
    {
        if (m.Bitmasks.ContainsKey(key) || !m.Enums.TryGetValue(key, out var values)) return;
        m.Bitmasks[key] = values.Select(v => new BitDef { Bit = int.Parse(v.Value), Symbol = v.Symbol!, Label = v.Label }).ToList();
    }

    // ---------------------------------------------------------------- commands

    [GeneratedRegex(@"Cmd_AddCommand\s*\(\s*""(?<name>[\w\-\+]+)""(?:[^""]*""(?<desc>[^""]*)"")?")]
    private static partial Regex AddCommandRx();

    [GeneratedRegex(@"\{\s*""(?<name>[\w\-]+)""\s*,\s*(?<fn>Svcmd_\w+|\w+_f)\b")]
    private static partial Regex SvcmdTableRx();

    private void ScanCommands(CapabilityManifest m)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name, string? desc, string module, string file, int line)
        {
            if (!seen.Add(name)) return;
            m.Commands.Add(new CommandInfo
            {
                Name = name, Description = string.IsNullOrWhiteSpace(desc) ? null : desc, Module = module,
                Confidence = Confidence.SourceDerived, Sources = [new SourceRef { Kind = "command", File = file, Line = line }],
            });
        }
        foreach (var dir in new[] { "server", "qcommon" })
        {
            string d = Path.Combine(_codemp, dir);
            if (!Directory.Exists(d)) continue;
            foreach (var file in Directory.EnumerateFiles(d, "*.cpp"))
            {
                var lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                    foreach (Match mm in AddCommandRx().Matches(lines[i]))
                        Add(mm.Groups["name"].Value, mm.Groups["desc"].Value, "engine", Rel(file), i + 1);
            }
        }
        string svcmds = Path.Combine(_codemp, "game", "g_svcmds.c");
        if (File.Exists(svcmds))
        {
            var lines = File.ReadAllLines(svcmds);
            for (int i = 0; i < lines.Length; i++)
                foreach (Match mm in SvcmdTableRx().Matches(lines[i]))
                    Add(mm.Groups["name"].Value, null, "game", Rel(svcmds), i + 1);
        }
        m.Commands = m.Commands.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Reads the cvar names from an upstream g_xcvar.h, to tell a fork's own cvars apart.</summary>
    public static HashSet<string> ReadXcvarNames(string path)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in File.ReadLines(path))
        {
            var mm = XcvarRx().Match(l);
            if (mm.Success && !mm.Groups["name"].Value.StartsWith("XCVAR")) set.Add(mm.Groups["name"].Value);
        }
        return set;
    }
}
