using System.Reflection;
using System.Text.Json.Nodes;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.Metadata;

/// <summary>One choice in a rule category: a named set of settings.</summary>
public sealed class RuleModule
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>The cfg the values were taken from.</summary>
    public string? Source { get; init; }
    /// <summary>Base JKA's own defaults for the category's settings.</summary>
    public bool IsVanilla { get; init; }
    public List<CvarAssignment> Set { get; init; } = [];
}

/// <summary>A kind of rule (game mode, saber system, force powers...). A server picks one module per category.</summary>
public sealed class RuleCategory
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public List<RuleModule> Modules { get; } = [];
    /// <summary>Every setting any module of the category sets.</summary>
    public HashSet<string> CvarNames { get; } = new(StringComparer.OrdinalIgnoreCase);
    public RuleModule? Find(string? id) => Modules.FirstOrDefault(m => m.Id == id);
}

/// <summary>
/// The rule categories for one game build: the packaged rulesets.json (values from real server cfgs) plus the
/// build's saber systems. Settings the build doesn't have are left out, never written.
/// </summary>
public sealed class RuleLibrary
{
    public const string ResourceName = "rulesets.json";
    public List<RuleCategory> Categories { get; } = [];
    private readonly GameCatalog? _catalog;

    public RuleCategory? Category(string id) => Categories.FirstOrDefault(c => c.Id == id);

    /// <summary>The built-in rulesets.json text.</summary>
    public static string PackagedJson()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                      ?? throw new InvalidOperationException("rulesets.json is missing from the program.");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>
    /// Loads the user's own rulesets.json when <paramref name="userFile"/> exists and reads correctly, else the
    /// built-in one. <paramref name="error"/> says why a user file was not used.
    /// </summary>
    public static RuleLibrary Load(GameCatalog? catalog, string? userFile, out string? error)
    {
        error = null;
        if (userFile != null && File.Exists(userFile))
        {
            try { return Parse(File.ReadAllText(userFile), catalog); }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or NullReferenceException or InvalidCastException or IOException)
            { error = $"{Path.GetFileName(userFile)} couldn't be read ({ex.Message}); using the built-in rule choices."; }
        }
        return Parse(PackagedJson(), catalog);
    }

    public static RuleLibrary Load(GameCatalog? catalog)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                      ?? throw new InvalidOperationException("rulesets.json is missing from the program.");
        using var r = new StreamReader(s);
        return Parse(r.ReadToEnd(), catalog);
    }

    private RuleLibrary(GameCatalog? catalog) => _catalog = catalog;

    public static RuleLibrary Parse(string json, GameCatalog? catalog)
    {
        var lib = new RuleLibrary(catalog);
        var baseManifest = PackagedManifests.Load(PackagedManifests.OpenJK);
        var root = JsonNode.Parse(json)!.AsObject();
        foreach (var cn in root["categories"]!.AsArray())
        {
            var cat = new RuleCategory { Id = (string)cn!["id"]!, Title = (string)cn["title"]! };
            if (cn["modules"] is JsonValue v && (string?)v == "saberSystems")
            {
                if (catalog == null) continue;
                var extra = cn["extra"]?.AsObject();
                foreach (var sys in catalog.AvailableSaberSystems)
                {
                    var set = catalog.ActivationFor(sys).Select(a => new CvarAssignment { Name = a.Name, Value = a.Value }).ToList();
                    var more = extra?[sys.Id] ?? extra?["*"];
                    if (more is JsonArray arr) set.AddRange(ReadSet(arr));
                    cat.Modules.Add(new RuleModule { Id = sys.Id, Title = sys.DisplayName, Description = sys.Description, Set = set, IsVanilla = sys.Id == "jka" });
                }
                if (cat.Modules.Count <= 1) continue;   // a build without other saber systems has nothing to choose
            }
            else if (cn["modules"] is JsonValue g && (string?)g == "gametypes")
            {
                // the game types of the build's own enum (gametype_t), with the common short names
                var labels = cn["labels"]?.AsObject();
                var choices = (catalog?.Find("g_gametype") ?? baseManifest?.Find("g_gametype"))?.Choices ?? [];
                foreach (var ch in choices)
                {
                    string title = ch.Symbol != null && labels?[ch.Symbol] is JsonValue l ? (string)l! : ch.Label;
                    cat.Modules.Add(new RuleModule
                    {
                        Id = ch.Symbol ?? ch.Value, Title = title, Description = $"g_gametype {ch.Value}: {ch.Label} ({ch.Symbol}).",
                        IsVanilla = ch.Value == "0", Set = [new CvarAssignment { Name = "g_gametype", Value = ch.Value }],
                    });
                }
                if (cat.Modules.Count == 0) continue;
            }
            else
            {
                var vanillaIds = new List<RuleModule>();
                foreach (var mn in cn["modules"]!.AsArray())
                {
                    bool vanilla = (string?)mn!["values"] == "vanilla";
                    var m = new RuleModule
                    {
                        Id = (string)mn["id"]!, Title = (string)mn["title"]!, Description = (string?)mn["description"] ?? "",
                        Source = (string?)mn["source"], IsVanilla = vanilla || (string)mn["id"]! == "vanilla",
                        Set = mn["set"] is JsonArray a ? ReadSet(a) : [],
                    };
                    cat.Modules.Add(m);
                    if (vanilla) vanillaIds.Add(m);
                }
                // Share the fourth preset's gameplay settings without taking over other selectors.
                if (cat.Id == "rules" && catalog?.Adapter.Id == NicJKAdapter.AdapterId &&
                    cat.Find("basejka_enforce") is { } baseline && cat.Find("nicjk_extended") == null)
                {
                    var preset = ServerPresetLibrary.Load().Presets.Single(p => p.Id == "nicjk_basejka_expanded_ffa");
                    var values = baseline.Set.ToDictionary(a => a.Name, a => a.Value, StringComparer.OrdinalIgnoreCase);
                    foreach (var (name, value) in preset.Cvars)
                        if (name is not ("g_forceBothSides" or "g_permodelanims"))
                            values[name] = value;
                    cat.Modules.Insert(cat.Modules.IndexOf(baseline) + 1, new RuleModule
                    {
                        Id = "nicjk_extended", Title = "NicJK extended rules",
                        Description = "Base JKA with ledge grab, expanded melee, Force progression, movement fixes and enhanced bots. Force sides and blocking stay as selected.",
                        Source = preset.Name,
                        Set = values.Select(pair => new CvarAssignment { Name = pair.Key, Value = pair.Value }).ToList()
                    });
                }
                foreach (var m in cat.Modules) foreach (var a in m.Set) cat.CvarNames.Add(a.Name);
                // "vanilla": base JKA's own default for each setting of the category, from the OpenJK source
                foreach (var m in vanillaIds)
                    foreach (var name in cat.CvarNames)
                        if (baseManifest?.Find(name)?.Default is { } d) m.Set.Add(new CvarAssignment { Name = name, Value = d });
            }
            foreach (var m in cat.Modules) foreach (var a in m.Set) cat.CvarNames.Add(a.Name);
            // drop what the build doesn't have: settings, then choices left with nothing of their own (for example
            // NicJK-only choices on base JKA or OpenJK), then categories with nothing to choose
            if (catalog != null)
            {
                foreach (var m in cat.Modules.ToList())
                {
                    bool hadSettings = m.Set.Count > 0;
                    m.Set.RemoveAll(a => !catalog.IsAvailable(a.Name));
                    if (hadSettings && m.Set.Count == 0) cat.Modules.Remove(m);
                }
                cat.CvarNames.RemoveWhere(n => !catalog.IsAvailable(n));
                if (cat.Modules.Count < 2 || cat.CvarNames.Count == 0) continue;
            }
            lib.Categories.Add(cat);
        }
        return lib;
    }

    private static List<CvarAssignment> ReadSet(JsonArray a) =>
        a.Select(x => new CvarAssignment { Name = (string)x!["name"]!, Value = (string)x["value"]! }).ToList();

    /// <summary>
    /// Puts a module's settings on the server: the category's other settings go back to the game default
    /// (removed from the cfg), then the module's values are set.
    /// </summary>
    public static void Apply(ServerInstance s, RuleCategory cat, RuleModule m)
    {
        foreach (var name in cat.CvarNames) s.Cvars.Remove(name);
        foreach (var a in m.Set) s.Cvars[a.Name] = a.Value;
        s.Rules[cat.Id] = m.Id;
    }

    /// <summary>The module the server's settings match, or null when they were changed by hand.
    /// <paramref name="defaultOf"/> gives the build's default for a setting the cfg leaves out.</summary>
    public static RuleModule? Matching(ServerInstance s, RuleCategory cat, Func<string, string?>? defaultOf = null)
    {
        bool Matches(RuleModule m) =>
            cat.CvarNames.All(n =>
            {
                var want = m.Set.FirstOrDefault(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase))?.Value ?? defaultOf?.Invoke(n);
                var have = s.Cvars.GetValueOrDefault(n) ?? defaultOf?.Invoke(n);
                return want == have;
            });
        if (cat.Find(s.Rules.GetValueOrDefault(cat.Id)) is { } chosen && Matches(chosen)) return chosen;
        return cat.Modules.FirstOrDefault(Matches);
    }

    /// <summary>Applies every category's vanilla module.</summary>
    public void ApplyVanilla(ServerInstance s)
    {
        foreach (var c in Categories)
            if (c.Modules.FirstOrDefault(m => m.IsVanilla) is { } v) Apply(s, c, v);
    }
}
