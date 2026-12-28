using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JA_ServerForge.Configuration;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.MapManager;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.Profiles;

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string Theme { get; set; } = "Dark";
    public bool ExpertMode { get; set; }
    public string? DataFolderOverride { get; set; }
}

/// <summary>Everything the program saves, in one versioned JSON file (state.json).</summary>
public sealed class AppState
{
    public const int CurrentSchema = 1;
    public int SchemaVersion { get; set; } = CurrentSchema;
    public List<GameInstallation> Installations { get; set; } = [];
    public List<ServerInstance> Servers { get; set; } = [];
    public int SharedServerPort { get; set; } = ServerInstance.DefaultPort;

    public void SetPortForAll(int port)
    {
        if (!PortChecker.IsValidPort(port)) throw new ArgumentOutOfRangeException(nameof(port));
        SharedServerPort = port;
        foreach (var server in Servers) server.Port = port;
    }
    public List<MapCycle> MapCycles { get; set; } = [];
    /// <summary>The server used last (selected or started). The program opens on it next time.</summary>
    public string? LastServerId { get; set; }
    /// <summary>Set once the first-run setup (find installations, create the vanilla server) has run.</summary>
    public bool FirstRunDone { get; set; }
    /// <summary>Built-in presets already turned into servers (deleting one doesn't bring it back).</summary>
    public List<string> CreatedPresets { get; set; } = [];
}

/// <summary>A server's settings saved for reuse (portable JSON). Secrets are left out unless the user asks.</summary>
public sealed class ServerProfile
{
    public const int CurrentSchema = 1;
    public int SchemaVersion { get; set; } = CurrentSchema;
    public string Name { get; set; } = "";
    public string? GameAdapterId { get; set; }
    public string? ModDir { get; set; }
    public ServerInstance Server { get; set; } = new();
    /// <summary>Only filled when the user chose to export secrets.</summary>
    public Dictionary<string, string>? Secrets { get; set; }
    public DateTime SavedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// The program's own data folder (settings, servers, profiles, bot lists, backups, logs), separate from the game.
/// Portable Data folder beside the executable unless JA_SERVERFORGE_HOME overrides it.
/// </summary>
public sealed class AppStorage
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public string Root { get; }
    public string StatePath => Path.Combine(Root, "state.json");
    public string ProfilesDir => Path.Combine(Root, "profiles");
    public string BotListsDir => Path.Combine(Root, "botlists");
    public string BackupsDir => Path.Combine(Root, "backups");
    public string LogsDir => Path.Combine(Root, "logs");
    public string DiscoveryDir => Path.Combine(Root, "discovery");
    public string InstancesDir => Path.Combine(Root, "instances");
    public BackupService Backups { get; }
    public SecretStore Secrets { get; }

    public AppStorage(string? root = null)
    {
        Root = root ?? DefaultRoot();
        foreach (var d in new[] { Root, ProfilesDir, BotListsDir, BackupsDir, LogsDir, DiscoveryDir, InstancesDir }) Directory.CreateDirectory(d);
        Backups = new BackupService(BackupsDir);
        Secrets = new SecretStore(Path.Combine(Root, "secrets.dat"));
    }

    public static string DefaultRoot()
    {
        if (Environment.GetEnvironmentVariable("JA_SERVERFORGE_HOME") is { Length: > 0 } env) return env;
        return Path.Combine(AppContext.BaseDirectory, "Data");
    }

    public string InstanceHome(ServerInstance s) => Path.Combine(InstancesDir, s.Id, "home");
    public string InstanceLog(ServerInstance s) => Path.Combine(LogsDir, $"{ServerInstance.SafeFilePart(s.Name)}_{s.Id[..6]}_{DateTime.Now:yyyyMMdd}.log");

    public AppState LoadState()
    {
        if (!File.Exists(StatePath)) return new AppState();
        var node = JsonNode.Parse(File.ReadAllText(StatePath))?.AsObject() ?? new JsonObject();
        Migrate(node);
        return node.Deserialize<AppState>(Json) ?? new AppState();
    }

    /// <summary>Upgrades older state files. Schema 1 is the first; later versions add steps here.</summary>
    private static void Migrate(JsonObject node)
    {
        int v = node["SchemaVersion"]?.GetValue<int>() ?? 1;
        if (v > AppState.CurrentSchema) throw new InvalidDataException($"The saved data was written by a newer JA_ServerForge (schema {v}).");
        node["SchemaVersion"] = AppState.CurrentSchema;
    }

    public void SaveState(AppState state)
    {
        string tmp = StatePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(state, Json));
        if (File.Exists(StatePath)) File.Copy(StatePath, StatePath + ".bak", overwrite: true);
        File.Move(tmp, StatePath, overwrite: true);
    }

    public AppSettings LoadSettings()
    {
        string p = Path.Combine(Root, "settings.json");
        try { return File.Exists(p) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(p), Json) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    public void SaveSettings(AppSettings s) => File.WriteAllText(Path.Combine(Root, "settings.json"), JsonSerializer.Serialize(s, Json));

    // ---- profiles

    public IEnumerable<string> ProfileFiles() => Directory.EnumerateFiles(ProfilesDir, "*.json").OrderBy(f => f);

    public static ServerProfile ReadProfile(string path)
    {
        var node = JsonNode.Parse(File.ReadAllText(path))?.AsObject() ?? throw new InvalidDataException("Empty profile.");
        int v = node["SchemaVersion"]?.GetValue<int>() ?? 1;
        if (v > ServerProfile.CurrentSchema) throw new InvalidDataException($"The profile was written by a newer JA_ServerForge (schema {v}).");
        var p = node.Deserialize<ServerProfile>(Json) ?? throw new InvalidDataException("Empty profile.");
        // a profile must never carry secrets inside the cvar table
        foreach (var k in p.Server.Cvars.Keys.Where(ServerInstance.IsSecret).ToList()) p.Server.Cvars.Remove(k);
        return p;
    }

    public static void WriteProfile(string path, ServerProfile p)
    {
        foreach (var k in p.Server.Cvars.Keys.Where(ServerInstance.IsSecret).ToList()) p.Server.Cvars.Remove(k);
        File.WriteAllText(path, JsonSerializer.Serialize(p, Json));
    }

    public static ServerInstance CloneServer(ServerInstance s) =>
        JsonSerializer.Deserialize<ServerInstance>(JsonSerializer.Serialize(s, Json), Json)!;
}

/// <summary>
/// Passwords for servers (rcon, join passwords). On Windows they are encrypted for the current user with DPAPI.
/// Elsewhere they are stored in a file only the user can read. They are never written to profiles, logs or the
/// state file.
/// </summary>
public sealed class SecretStore(string path)
{
    private readonly object _lock = new();
    private static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    private Dictionary<string, string> Load()
    {
        if (!File.Exists(path)) return [];
        try
        {
            byte[] data = File.ReadAllBytes(path);
            if (OperatingSystem.IsWindows()) data = Unprotect(data);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(data)) ?? [];
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException) { return []; }
    }

    private void Save(Dictionary<string, string> d)
    {
        byte[] data = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(d));
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllBytes(path, Protect(data));
            return;
        }

        // Restrict access before writing the first byte, even when replacing an older file.
        const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        string temp = path + "." + Path.GetRandomFileName();
        var options = new FileStreamOptions
        {
            Access = FileAccess.Write, Mode = FileMode.CreateNew, Share = FileShare.None, UnixCreateMode = owner
        };
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, options))
            {
                created = true;
                File.SetUnixFileMode(stream.SafeFileHandle, owner);
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temp);
        }
    }

    private static string Key(string serverId, string name) => serverId + "/" + name.ToLowerInvariant();

    public string? Get(string serverId, string name) { lock (_lock) return Load().GetValueOrDefault(Key(serverId, name)); }

    public void Set(string serverId, string name, string? value)
    {
        lock (_lock)
        {
            var d = Load();
            if (string.IsNullOrEmpty(value)) d.Remove(Key(serverId, name)); else d[Key(serverId, name)] = value;
            Save(d);
        }
    }

    public Dictionary<string, string> AllFor(string serverId)
    {
        lock (_lock)
            return Load().Where(kv => kv.Key.StartsWith(serverId + "/")).ToDictionary(kv => kv.Key[(serverId.Length + 1)..], kv => kv.Value);
    }

    public void RemoveServer(string serverId)
    {
        lock (_lock)
        {
            var d = Load();
            foreach (var k in d.Keys.Where(k => k.StartsWith(serverId + "/")).ToList()) d.Remove(k);
            Save(d);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static byte[] Protect(byte[] data) => ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
}
