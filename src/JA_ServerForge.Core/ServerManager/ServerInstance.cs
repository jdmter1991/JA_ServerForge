using System.Text.Json.Serialization;
using JA_ServerForge.MapManager;

namespace JA_ServerForge.ServerManager;

[JsonConverter(typeof(JsonStringEnumConverter<HostingMode>))]
public enum HostingMode
{
    /// <summary>dedicated 1: no master server heartbeats.</summary>
    Lan = 1,
    /// <summary>dedicated 2: heartbeats to the master servers (codemp/server/sv_main.cpp).</summary>
    Internet = 2,
}

/// <summary>A server the user runs: which installation, which cfg it writes, its port and its settings.</summary>
public sealed class ServerInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New server";
    public string InstallationId { get; set; } = "";
    public HostingMode Mode { get; set; } = HostingMode.Lan;
    public const int DefaultPort = 29071;
    public int Port { get; set; } = DefaultPort;
    /// <summary>The server cfg file name, run with +exec. Written into the folder below.</summary>
    public string ConfigFileName { get; set; } = "";
    /// <summary>"mod" (the mod folder), "base", or "home" (this server's own fs_homepath, so nothing is written
    /// into the game folder). The game finds the file in any of them.</summary>
    public string ConfigFolder { get; set; } = "home";
    /// <summary>Run the server with its own fs_homepath under the program's data folder. Archived cvars,
    /// logs and ban lists then stay with this server and can't leak into another one.</summary>
    public bool IsolatedHome { get; set; } = true;
    /// <summary>Cvar values this program sets (name -> value). Secrets are not stored here; see SecretNames.</summary>
    public Dictionary<string, string> Cvars { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Lines written verbatim after the generated settings (expert mode).</summary>
    public List<string> ExtraLines { get; set; } = [];
    /// <summary>The rule module picked in each category (category id -> module id), see RuleLibrary.</summary>
    public Dictionary<string, string> Rules { get; set; } = new();
    public string? BotListFile { get; set; }
    public MapCycle? MapCycle { get; set; }
    /// <summary>No rotation of our own: the game cycles through every installed map that supports the game
    /// mode (g_autoMapCycle 1, G_RefreshNextMap in codemp/game/g_bot.c).</summary>
    public bool AutoMapCycle { get; set; }
    /// <summary>The built-in preset this server was created from (presets.json), if any.</summary>
    public string? PresetId { get; set; }
    /// <summary>Only offered while the server's game is NicJK.</summary>
    public bool RequiresNicJK { get; set; }
    /// <summary>The map to start on when there is no rotation.</summary>
    public string? StartMap { get; set; } = "mp/ffa1";
    public List<string> ExtraArguments { get; set; } = [];
    public string? ProfileName { get; set; }
    public bool UseRcon { get; set; } = true;

    /// <summary>Cvars whose values are secrets: kept in the secret store, never in profiles or logs.</summary>
    public static readonly string[] SecretNames = ["rconpassword", "g_password", "sv_privatePassword", "g_adminPassword", "g_fullAdminPass", "g_juniorAdminPass"];
    public static bool IsSecret(string cvar) => SecretNames.Contains(cvar, StringComparer.OrdinalIgnoreCase) || cvar.Contains("password", StringComparison.OrdinalIgnoreCase);

    public string EffectiveConfigFileName => string.IsNullOrWhiteSpace(ConfigFileName) ? $"jasf_{SafeFilePart(Name)}_{Id[..6]}.cfg" : ConfigFileName;

    public static string SafeFilePart(string s)
    {
        var chars = s.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray();
        string r = new string(chars).Trim('_');
        while (r.Contains("__")) r = r.Replace("__", "_");
        return r.Length == 0 ? "server" : r.Length > 32 ? r[..32] : r;
    }
}
