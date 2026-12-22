using JA_ServerForge.Metadata;

namespace JA_ServerForge.GameAdapters;

/// <summary>Whether the selected build has a cvar.</summary>
public enum Presence
{
    /// <summary>The build reported it in its cvar list.</summary>
    InBuildRuntime,
    /// <summary>Its name is in the build's executable or game module.</summary>
    InBuildBinary,
    /// <summary>The build was checked and doesn't have it.</summary>
    NotInBuild,
    /// <summary>The build couldn't be checked.</summary>
    Unknown,
}

/// <summary>
/// Everything the interface can offer for one installation: the adapter's manifest, checked against what the
/// selected build really has, plus cvars found at runtime, in imported cfg files, or added by the user.
/// </summary>
public sealed class GameCatalog
{
    public required IGameAdapter Adapter { get; init; }
    public required CapabilityManifest Manifest { get; init; }
    public Dictionary<string, Presence> PresenceByName { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool CheckedByRuntime { get; private set; }
    public bool CheckedByBinary { get; private set; }
    public List<string> Notes { get; } = [];

    public Presence PresenceOf(string name) => PresenceByName.GetValueOrDefault(name, Presence.Unknown);
    /// <summary>Whether the interface may offer the cvar. Cvars kept only for older builds ("legacy") need
    /// positive evidence that this build has them; everything else is offered unless shown to be missing.</summary>
    public bool IsAvailable(string name)
    {
        var c = Manifest.Find(name);
        if (c == null) return false;
        var p = PresenceOf(name);
        return c.Tags.Contains("legacy") ? p is Presence.InBuildRuntime or Presence.InBuildBinary : p != Presence.NotInBuild;
    }
    // The generator tags game-module additions. Also include server/engine settings
    // absent from the upstream table, without hiding shared cvars such as sv_maxRate.
    public static bool NicJKOnly(string name) =>
        PackagedManifests.Load(PackagedManifests.NicJK)?.HasCvar(name) == true &&
        PackagedManifests.Load(PackagedManifests.OpenJK)?.HasCvar(name) == false;

    public bool IsNicJKSetting(CvarInfo c) => Adapter.Id == NicJKAdapter.AdapterId &&
        !c.IsReadOnly && IsAvailable(c.Name) &&
        (c.Tags.Contains("nicjk") || NicJKOnly(c.Name) || c.Name.Equals("g_debugMelee", StringComparison.OrdinalIgnoreCase) ||
         (PresenceOf(c.Name) == Presence.InBuildRuntime && c.Name.StartsWith("g_", StringComparison.OrdinalIgnoreCase)
            && PackagedManifests.Load(PackagedManifests.OpenJK)?.HasCvar(c.Name) == false));

    public CvarInfo? Find(string name) => Manifest.Find(name);

    /// <summary>Cvars the interface should list (hides those the build doesn't have).</summary>
    public IEnumerable<CvarInfo> AvailableCvars => Manifest.Cvars.Where(c => IsAvailable(c.Name));

    public IEnumerable<SaberSystemDef> AvailableSaberSystems =>
        Manifest.SaberSystems.Where(s => s.RequiresCvars.All(IsAvailable));

    public IEnumerable<FeatureSection> AvailableBlockModes =>
        Manifest.BlockModes.Where(b => b.RequiresCvars.All(IsAvailable));

    /// <summary>The assignments that select a saber system in this build, skipping cvars the build doesn't have.</summary>
    public List<CvarAssignment> ActivationFor(SaberSystemDef sys) => sys.Activate.Where(a => IsAvailable(a.Name)).ToList();

    /// <summary>Which saber system a set of cvar values selects, by the same rules as the game
    /// (JK2 1.02 wins over jka_jk2_1.02; neither means JKA).</summary>
    public SaberSystemDef? CurrentSaberSystem(Func<string, string?> valueOf)
    {
        var systems = AvailableSaberSystems.ToList();
        // the most specific match wins: a system whose own switches are all on, checked in the order that the
        // game gives priority (systems with requirements first, JKA last)
        foreach (var sys in systems.Where(s => s.RequiresCvars.Count > 0))
        {
            var own = sys.Activate.Where(a => sys.RequiresCvars.Contains(a.Name) && IsAvailable(a.Name));
            if (own.All(a => (valueOf(a.Name) ?? Find(a.Name)?.Default) == a.Value)) return sys;
        }
        return systems.FirstOrDefault(s => s.RequiresCvars.Count == 0);
    }

    public static GameCatalog Build(GameInstallation inst, InstallationEvidence? evidence = null, IEnumerable<CvarInfo>? imported = null, IEnumerable<CvarInfo>? userDefined = null)
    {
        var adapter = AdapterRegistry.Get(inst.AdapterId);
        var m = adapter.LoadManifest();
        var cat = new GameCatalog { Adapter = adapter, Manifest = m };
        cat.Notes.Add(adapter.MetadataNote);

        // runtime list: the strongest evidence of what the build has
        RuntimeCvarList.Result? runtime = null;
        if (inst.RuntimeCvarListPath != null && File.Exists(inst.RuntimeCvarListPath))
        {
            runtime = RuntimeCvarList.ParseFile(inst.RuntimeCvarListPath);
            if (runtime.Cvars.Count == 0) runtime = null;
        }
        if (runtime != null)
        {
            cat.CheckedByRuntime = true;
            var names = runtime.Cvars.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var c in m.Cvars) cat.PresenceByName[c.Name] = names.ContainsKey(c.Name) ? Presence.InBuildRuntime : Presence.NotInBuild;
            foreach (var rc in runtime.Cvars)
            {
                var known = m.Find(rc.Name);
                if (known == null)
                {
                    rc.Category = Categorizer.Categorize(rc.Name);
                    m.Cvars.Add(rc);
                    cat.PresenceByName[rc.Name] = Presence.InBuildRuntime;
                }
                else
                {
                    known.Sources.Add(rc.Sources[0]);
                    if (known.Description == null && rc.Description != null) known.Description = rc.Description;
                    if (known.Flags.Count == 0) known.Flags = rc.Flags;
                    if (known.Confidence == Confidence.Unverified) known.Confidence = Confidence.Runtime;
                }
            }
            m.InvalidateIndex();
            cat.Notes.Add($"Checked against this build's own cvar list ({runtime.Cvars.Count} cvars, captured {inst.RuntimeCvarListUtc:yyyy-MM-dd HH:mm} UTC).");
        }
        else
        {
            evidence ??= InstallationDetector.GatherEvidence(inst);
            if (evidence.ExeStrings.Count > 0 && evidence.GameModuleStrings.Count > 0)
            {
                cat.CheckedByBinary = true;
                foreach (var c in m.Cvars)
                {
                    bool has = evidence.HasCvarString(c.Name);
                    cat.PresenceByName[c.Name] = has ? Presence.InBuildBinary : Presence.NotInBuild;
                    if (has && c.Confidence == Confidence.Unverified) c.Notes = "Its name is in this build's binaries.";
                }
                cat.Notes.Add("Checked by looking for each option's name in the server executable and game module. Run option discovery for a full check.");
            }
            else
            {
                cat.Notes.Add("This build couldn't be checked (no executable or game module found to read). Options may include some the build doesn't have.");
                foreach (var c in m.Cvars.Where(c => c.Tags.Contains("legacy"))) cat.PresenceByName[c.Name] = Presence.NotInBuild;
            }
        }

        foreach (var src in new[] { imported, userDefined })
        {
            if (src == null) continue;
            foreach (var c in src)
            {
                if (m.HasCvar(c.Name)) continue;
                c.Category = Categorizer.Categorize(c.Name);
                m.Cvars.Add(c);
                m.InvalidateIndex();
                cat.PresenceByName[c.Name] = Presence.Unknown;
            }
        }
        return cat;
    }
}
