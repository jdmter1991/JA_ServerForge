using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;

namespace JA_ServerForge.ServerManager;

/// <summary>Starting points for a new server.</summary>
public static class ServerPresets
{
    public const string VanillaName = "Vanilla Base JKA";

    /// <summary>
    /// The basic settings of a stock Base JKA server, written out so the cfg says what the server runs.
    /// Values are the base game's own defaults, read from the packaged OpenJK manifest (OpenJK keeps the
    /// original Raven defaults), never typed in here. Where a mod's build changed one of these defaults
    /// (NicJK changes fraglimit, for example), the cfg sets the base value back.
    /// </summary>
    public static readonly string[] VanillaCvars =
    [
        "sv_maxclients", "g_gametype", "fraglimit", "timelimit", "capturelimit", "duel_fraglimit",
        "g_forcePowerDisable", "g_weaponDisable", "g_duelWeaponDisable", "g_maxForceRank", "g_forceBasedTeams",
        "g_friendlyFire", "g_friendlySaber", "g_teamAutoJoin", "g_teamForceBalance", "g_saberLocking",
        "g_privateDuel", "g_dismember", "g_inactivity", "g_doWarmup", "g_warmup", "bot_minplayers",
    ];

    /// <summary>A new LAN server with base JKA's defaults, Free For All on mp/ffa1, no bots and no rotation.</summary>
    public static ServerInstance Vanilla(GameInstallation? inst, GameCatalog? catalog)
    {
        var s = new ServerInstance
        {
            Name = VanillaName,
            InstallationId = inst?.Id ?? "",
            Mode = HostingMode.Lan,
            StartMap = "mp/ffa1",
            ConfigFolder = "home",
            ProfileName = VanillaName,
        };
        var baseManifest = PackagedManifests.Load(PackagedManifests.OpenJK);
        foreach (var name in VanillaCvars)
        {
            if (baseManifest?.Find(name)?.Default is not { } value) continue;
            if (catalog != null && !catalog.IsAvailable(name)) continue;
            s.Cvars[name] = value;
        }
        s.Cvars["sv_hostname"] = "Jedi Academy server";
        var library = RuleLibrary.Load(catalog);
        library.ApplyVanilla(s);
        // NicJK enables native fighting for compatible characters by default.
        // Vanilla and ESL must opt out even before a named preset is applied.
        if (catalog?.Adapter.Id == NicJKAdapter.AdapterId &&
            library.Category("rots") is { } rots && rots.Find("off") is { } disabled)
            RuleLibrary.Apply(s, rots, disabled);
        return s;
    }

    /// <summary>A new server with the same settings as <paramref name="source"/>: new id, own cfg file name,
    /// and the source port. The caller applies the shared port and copies passwords from the secret store.</summary>
    public static ServerInstance CopyOf(ServerInstance source, string name)
    {
        var s = Profiles.AppStorage.CloneServer(source);
        s.Id = Guid.NewGuid().ToString("N");
        s.Name = name;
        s.ConfigFileName = "";
        return s;
    }

    /// <summary>The installation a vanilla server should use: one that has a dedicated server program, plain base
    /// JKA (no mod folder) when there is such a one.</summary>
    public static GameInstallation? PreferredForVanilla(IEnumerable<GameInstallation> installations)
    {
        var list = installations.ToList();
        var runnable = list.Where(i => !string.IsNullOrEmpty(i.DedicatedExe) && File.Exists(i.DedicatedExe)).ToList();
        var pool = runnable.Count > 0 ? runnable : list;
        return pool.FirstOrDefault(i => i.ModDir == null) ?? pool.FirstOrDefault();
    }
}
