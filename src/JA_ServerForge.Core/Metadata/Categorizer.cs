namespace JA_ServerForge.Metadata;

/// <summary>
/// Puts cvars into the groups the interface shows. This only decides where a setting is listed; it never
/// changes what a setting is or does. Rules are tried in order and the first match wins.
/// </summary>
public static class Categorizer
{
    public const string Identity = "Server identity";
    public const string Access = "Access and passwords";
    public const string Players = "Players and teams";
    public const string Gameplay = "Gameplay";
    public const string Saber = "Saber combat";
    public const string Force = "Force";
    public const string Weapons = "Weapons";
    public const string Bots = "Bots";
    public const string Maps = "Maps and rotation";
    public const string Network = "Network";
    public const string Performance = "Performance";
    public const string Voting = "Voting";
    public const string Duel = "Duel";
    public const string Siege = "Siege";
    public const string Vehicles = "Vehicles";
    public const string Logging = "Logging";
    public const string Files = "Files and downloads";
    public const string Debug = "Debug and cheats";
    public const string Other = "Other";
    /// <summary>Client cvars (cg_, r_, cl_, ui_ ...) a server build may also register; they don't change the server.</summary>
    public const string Client = "Client-side (no effect on a server)";

    public static bool IsClientSide(string n) =>
        n.StartsWith("cg_") || n.StartsWith("r_") || n.StartsWith("cl_") || n.StartsWith("ui_") || n.StartsWith("s_") || n.StartsWith("in_") ||
        n.StartsWith("vid_") || n.StartsWith("con_") || n.StartsWith("snd_") || n.StartsWith("joy_") || n.StartsWith("m_");

    private static readonly (Func<string, bool> match, string category)[] Rules =
    [
        (n => n is "sv_hostname" or "g_motd" or "g_consoleMOTD" or "g_centerMOTD" or "g_centerMOTDTime", Identity),
        (n => n.Contains("password", StringComparison.OrdinalIgnoreCase) || n.StartsWith("rcon") || n.Contains("ban", StringComparison.OrdinalIgnoreCase) || n.Contains("whitelist", StringComparison.OrdinalIgnoreCase) || n.Contains("antiFake", StringComparison.OrdinalIgnoreCase), Access),
        (n => n.StartsWith("bot_") || n.StartsWith("d_bot") || (n.Contains("Bot", StringComparison.Ordinal) && !n.Contains("Both", StringComparison.Ordinal)) || n.StartsWith("bot") || n == "minimumPlayers", Bots),
        (n => n.Contains("vote", StringComparison.OrdinalIgnoreCase), Voting),
        (n => n.Contains("saber", StringComparison.OrdinalIgnoreCase) || n.Contains("Block", StringComparison.Ordinal) || n.StartsWith("japp_saber") || n.Contains("sabersystem", StringComparison.OrdinalIgnoreCase) || n.Contains("lightsaber", StringComparison.OrdinalIgnoreCase), Saber),
        (n => n.Contains("force", StringComparison.OrdinalIgnoreCase) || n.Contains("grip", StringComparison.OrdinalIgnoreCase) || n.Contains("Absorb", StringComparison.Ordinal), Force),
        (n => n.Contains("weapon", StringComparison.OrdinalIgnoreCase) || n.Contains("ammo", StringComparison.OrdinalIgnoreCase) || n.Contains("Damage", StringComparison.Ordinal) || n.Contains("Dmg", StringComparison.Ordinal) || n.Contains("rocket", StringComparison.OrdinalIgnoreCase) || n.Contains("blaster", StringComparison.OrdinalIgnoreCase) || n.Contains("disruptor", StringComparison.OrdinalIgnoreCase), Weapons),
        (n => n.Contains("duel", StringComparison.OrdinalIgnoreCase), Duel),
        (n => n.Contains("siege", StringComparison.OrdinalIgnoreCase), Siege),
        (n => n.Contains("vehicle", StringComparison.OrdinalIgnoreCase) || n.Contains("fighter", StringComparison.OrdinalIgnoreCase) || n.StartsWith("bg_fighter"), Vehicles),
        (n => n.Contains("map", StringComparison.OrdinalIgnoreCase) && !n.Contains("lightmap", StringComparison.OrdinalIgnoreCase) || n.Contains("cycle", StringComparison.OrdinalIgnoreCase) || n == "nextmap" || n.Contains("Intermission", StringComparison.OrdinalIgnoreCase), Maps),
        (n => n is "sv_maxclients" or "sv_privateClients" or "g_teamAutoJoin" or "g_teamForceBalance" or "g_maxGameClients" or "g_inactivity" or "g_spectatorInactivity" or "sv_maxTeamSize" or "g_maxConnPerIP" || n.Contains("team", StringComparison.OrdinalIgnoreCase) || n.Contains("spectator", StringComparison.OrdinalIgnoreCase) || n.Contains("client", StringComparison.OrdinalIgnoreCase) && n.StartsWith("sv_"), Players),
        (n => n.StartsWith("net_") || n.StartsWith("sv_master") || n is "dedicated" or "sv_timeout" or "sv_zombietime" or "sv_reconnectlimit" or "sv_maxRate" or "sv_minRate" or "sv_maxPing" or "sv_minPing" or "sv_floodProtect" or "sv_lanForceRate" or "sv_snapsMin" or "sv_snapsMax" or "sv_snapsPolicy" || n.Contains("rate", StringComparison.OrdinalIgnoreCase) && n.StartsWith("sv_") || n.Contains("ping", StringComparison.OrdinalIgnoreCase), Network),
        (n => n is "sv_fps" or "com_maxfps" or "com_hunkmegs" or "com_affinity" || n.Contains("unlagged", StringComparison.OrdinalIgnoreCase) || n.Contains("smoothClients", StringComparison.OrdinalIgnoreCase), Performance),
        (n => n.Contains("log", StringComparison.OrdinalIgnoreCase), Logging),
        (n => n.StartsWith("fs_") || n.Contains("download", StringComparison.OrdinalIgnoreCase) || n.Contains("pure", StringComparison.OrdinalIgnoreCase) || n.StartsWith("sv_http"), Files),
        (n => n.StartsWith("d_") || n.StartsWith("com_") || n.StartsWith("developer") || n.Contains("debug", StringComparison.OrdinalIgnoreCase) || n.Contains("cheat", StringComparison.OrdinalIgnoreCase), Debug),
        (n => n.StartsWith("g_") || n.StartsWith("bg_") || n is "fraglimit" or "timelimit" or "capturelimit" or "dmflags" or "handicap" || n.StartsWith("jp_") || n.StartsWith("japp_"), Gameplay),
    ];

    public static string Categorize(string name)
    {
        if (IsClientSide(name)) return Client;
        foreach (var (match, cat) in Rules)
            if (match(name)) return cat;
        return Other;
    }

    public static readonly string[] Order =
    [Identity, Access, Players, Gameplay, Saber, Force, Weapons, Bots, Maps, Duel, Siege, Vehicles, Voting, Network, Performance, Logging, Files, Debug, Other, Client];
}
