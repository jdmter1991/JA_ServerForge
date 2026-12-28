using System.Reflection;
using System.Text.Json;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.MapManager;
using JA_ServerForge.Metadata;

namespace JA_ServerForge.ServerManager;

/// <summary>A built-in server preset (presets.json): one choice per rule category plus a bot list and a rotation.</summary>
public sealed class ServerPresetDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool RequiresNicJK { get; set; }
    public string? Source { get; set; }
    public string? Hostname { get; set; }
    public string Mode { get; set; } = "Lan";
    public string? MaxClients { get; set; }
    public Dictionary<string, string> Rules { get; set; } = [];
    /// <summary>Individual build-supported overrides applied after the base rule choices.</summary>
    public Dictionary<string, string> Cvars { get; set; } = [];
    /// <summary>Packages from other games without which this preset makes no sense (GamePacks).</summary>
    public List<string> Needs { get; set; } = [];
    public string? Bots { get; set; }
    /// <summary>Previous roster used on installations without the preferred list.</summary>
    public string? FallbackBots { get; set; }
    public string? Rotation { get; set; }
}

public sealed class ServerPresetFile
{
    public List<MapCycle> Rotations { get; set; } = [];
    public List<ServerPresetDef> Presets { get; set; } = [];
}

/// <summary>The built-in presets, and making servers from them.</summary>
public static class ServerPresetLibrary
{
    public const string ResourceName = "presets.json";
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static ServerPresetFile Load()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                      ?? throw new InvalidOperationException("presets.json is missing from the program.");
        return JsonSerializer.Deserialize<ServerPresetFile>(s, Options) ?? new ServerPresetFile();
    }

    /// <summary>Whether a preset can be offered on this installation (NicJK presets need NicJK).</summary>
    public static bool Fits(ServerPresetDef p, GameInstallation inst) => !p.RequiresNicJK || inst.AdapterId == NicJKAdapter.AdapterId;

    /// <summary>
    /// A server made from a preset: base JKA settings first, then the preset's choices. Choices the build doesn't
    /// have are skipped; the bot list is only used when the file is in the game folders.
    /// </summary>
    public static ServerInstance Create(ServerPresetDef p, ServerPresetFile file, GameInstallation inst, GameCatalog catalog, RuleLibrary rules)
    {
        var s = ServerPresets.Vanilla(inst, catalog);
        s.Name = p.Name;
        s.ProfileName = null;
        s.PresetId = p.Id;
        s.RequiresNicJK = p.RequiresNicJK;
        s.Mode = Enum.TryParse<HostingMode>(p.Mode, true, out var m) ? m : HostingMode.Lan;
        if (p.Hostname != null) s.Cvars["sv_hostname"] = p.Hostname;
        if (p.MaxClients != null) s.Cvars["sv_maxclients"] = p.MaxClients;
        foreach (var (category, module) in p.Rules)
            if (rules.Category(category) is { } c && c.Find(module) is { } mod) RuleLibrary.Apply(s, c, mod);
        foreach (var (name, value) in p.Cvars)
            if (catalog.IsAvailable(name) && catalog.Find(name) is { IsReadOnly: false } && !ServerInstance.IsSecret(name))
                s.Cvars[name] = value;
            else
                s.Cvars.Remove(name); // Runtime detection can supersede an earlier rule catalog.
        // Resolve the user's local roster at creation. Never import the bot names into a preset.
        s.BotListFile = new[] { p.Bots, p.FallbackBots }.FirstOrDefault(name =>
            !string.IsNullOrWhiteSpace(name) && inst.SearchFolders.Any(f => File.Exists(Path.Combine(f, name))));
        if (p.Rotation != null && file.Rotations.FirstOrDefault(r => r.Name == p.Rotation) is { } rot)
            s.MapCycle = Profiles.AppStorage.CloneServer(new ServerInstance { MapCycle = rot }).MapCycle;
        return s;
    }

    /// <summary>Build a candidate without mutating the open server. Keep the instance and its private
    /// settings, but take gameplay, map rotation and bots from its current built-in preset.</summary>
    public static ServerInstance DefaultsFor(ServerInstance current, ServerPresetFile file,
        GameInstallation inst, GameCatalog catalog, RuleLibrary rules)
    {
        ServerInstance fresh;
        if (current.PresetId == null)
            fresh = ServerPresets.Vanilla(inst, catalog);
        else
        {
            var preset = file.Presets.FirstOrDefault(p => p.Id == current.PresetId);
            if (preset == null || !Fits(preset, inst))
                throw new InvalidOperationException("The selected game has no matching built-in preset.");
            fresh = Create(preset, file, inst, catalog, rules);
        }
        // The secret store and isolated home are keyed by this id. Never promote LAN to Internet.
        fresh.Id = current.Id;
        fresh.Name = current.Name;
        fresh.InstallationId = current.InstallationId;
        fresh.Port = current.Port;
        fresh.Mode = current.Mode;
        fresh.IsolatedHome = current.IsolatedHome;
        fresh.ConfigFolder = current.ConfigFolder;
        fresh.ConfigFileName = current.ConfigFileName;
        fresh.UseRcon = current.UseRcon;
        if (current.Cvars.TryGetValue("sv_hostname", out var host)) fresh.Cvars["sv_hostname"] = host;
        return fresh;
    }
}
