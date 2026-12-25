using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JA_ServerForge.App.Services;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.ViewModels;

/// <summary>A page that lists settings of the selected server, grouped, with a filter box.</summary>
public abstract partial class CvarPageViewModel(AppServices services) : PageViewModel(services)
{
    public override bool NeedsServer => true;
    public ObservableCollection<CvarGroupViewModel> Groups { get; } = [];
    [ObservableProperty] private string _filter = "";
    [ObservableProperty] private bool _showOnlySet;
    [ObservableProperty] private string _summary = "";

    protected GameCatalog? Catalog => Services.CurrentCatalog;
    protected ServerInstance? Server => Services.CurrentServer;

    /// <summary>The settings this page shows, grouped.</summary>
    protected abstract IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat);

    partial void OnFilterChanged(string value) => Refresh();
    partial void OnShowOnlySetChanged(bool value) => Refresh();

    public override void Refresh()
    {
        Groups.Clear();
        if (Catalog is not { } cat || Server is not { } s) return;
        int total = 0;
        foreach (var (group, cvars) in Select(cat))
        {
            var items = cvars.Where(c => cat.PresenceOf(c.Name) != Presence.NotInBuild)
                .Where(c => Matches(c))
                .Where(c => !ShowOnlySet || s.Cvars.ContainsKey(c.Name))
                .Select(c => Editor(c, cat, s)).ToList();
            if (items.Count == 0) continue;
            total += items.Count;
            Groups.Add(new CvarGroupViewModel(group, items));
        }
        Summary = $"{total} settings";
        AfterRefresh(cat, s);
    }

    protected virtual void AfterRefresh(GameCatalog cat, ServerInstance s) { }

    protected CvarEditorViewModel Editor(CvarInfo c, GameCatalog cat, ServerInstance s) =>
        new(c, cat.PresenceOf(c.Name), s, OnValueChanged, n => Services.Secret(s, n), (n, v) => Services.Storage.Secrets.Set(s.Id, n, v));

    protected virtual void OnValueChanged() => Services.Save();

    private bool Matches(CvarInfo c)
    {
        if (string.IsNullOrWhiteSpace(Filter)) return true;
        return c.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase)
            || (c.DisplayName?.Contains(Filter, StringComparison.OrdinalIgnoreCase) ?? false)
            || (c.Description?.Contains(Filter, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    [RelayCommand]
    private async Task PreviewSave()
    {
        if (Server is { } s) await new ServerActions(Services).PreviewAndSaveAsync(s, Dialogs);
    }

    protected static IEnumerable<CvarInfo> Named(GameCatalog cat, params string[] names) =>
        names.Select(cat.Find).Where(c => c != null)!;
}

/// <summary>Ordinary server settings: identity, access, players, game rules, network, with network checks.</summary>
public partial class GeneralSettingsViewModel(AppServices services) : CvarPageViewModel(services)
{
    public override string Title => "General Server Settings";
    public override string Glyph => "⚙";
    public HostingMode[] Modes { get; } = [HostingMode.Lan, HostingMode.Internet];
    [ObservableProperty] private HostingMode _mode;
    [ObservableProperty] private decimal _port;
    [ObservableProperty] private string _diagnostics = "";
    private bool _loading;

    // Shown when the build has them. Names come from the engine and game sources; none are assumed.
    private static readonly (string group, string[] names)[] Layout =
    [
        ("Identity and visibility", ["sv_hostname", "g_motd", "g_consoleMOTD", "g_centerMOTD", "g_centerMOTDTime", "sv_master1", "sv_master2", "sv_master3", "sv_master4", "sv_master5", "sv_allowDownload", "sv_pure"]),
        ("Access", ["g_password", "rconpassword", "sv_privateClients", "sv_privatePassword", "g_needpass", "g_filterBan", "g_maxConnPerIP", "sv_floodProtect"]),
        ("Players", ["sv_maxclients", "g_maxGameClients", "g_inactivity", "g_spectatorInactivity", "g_teamAutoJoin", "g_teamForceBalance", "sv_maxTeamSize", "g_allowSamePlayerNames", "sv_timeout", "sv_zombietime"]),
        ("Game rules", ["g_gametype", "fraglimit", "timelimit", "capturelimit", "duel_fraglimit", "g_duelWeaponDisable", "g_friendlyFire", "g_friendlySaber", "g_doWarmup", "g_warmup", "g_forceRespawn", "g_respawnInvulnerability", "dmflags", "g_autoMapCycle", "d_noIntermissionWait"]),
        ("Network and performance", ["sv_fps", "sv_maxRate", "sv_minRate", "sv_maxPing", "sv_minPing", "sv_snapsMin", "sv_snapsMax", "sv_lanForceRate", "g_smoothClients", "g_unlagged"]),
    ];

    protected override IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat) =>
        Layout.Select(l => (l.group, Named(cat, l.names)));

    protected override void AfterRefresh(GameCatalog cat, ServerInstance s)
    {
        _loading = true;
        Mode = s.Mode;
        Port = s.Port;
        _loading = false;
        RunDiagnostics();
    }

    partial void OnModeChanged(HostingMode value) { if (!_loading && Server is { } s) { s.Mode = value; Services.Save(); RunDiagnostics(); } }
    partial void OnPortChanged(decimal value) { if (!_loading && Server is { } s) { s.Port = (int)value; Services.Save(); RunDiagnostics(); } }

    [RelayCommand]
    private void RunDiagnostics()
    {
        if (Server is not { } s) return;
        var lines = new List<string>();
        bool running = Services.Processes.TryGetValue(s.Id, out var p) && p.State is ServerState.Running or ServerState.Starting;
        lines.Add($"Mode: {(s.Mode == HostingMode.Internet ? "Internet (dedicated 2): the server announces itself to the master servers." : "LAN (dedicated 1): no master server heartbeats; players on your network find it with the LAN browser or connect by address.")}");
        lines.Add($"Port: UDP {s.Port}. " + (!PortChecker.IsValidPort(s.Port) ? "Not usable: pick one from 1024 to 65535." : running ? "This server is using it now." : PortChecker.IsUdpPortFree(s.Port) ? "Free on this computer." : "Another program is using it."));
        var other = Services.State.Servers.Where(o => o != s && o.Port == s.Port).Select(o => o.Name).ToList();
        if (other.Count > 0) lines.Add($"Also set to this port: {string.Join(", ", other)}. Only one of them can run at a time.");
        lines.Add("The server listens on all network interfaces. Addresses of this computer: " + string.Join(", ", PortChecker.LocalAddresses().Select(a => a.ToString()).DefaultIfEmpty("none found")));
        lines.Add("Firewall: allow the server executable (or UDP port " + s.Port + ") in your firewall. JA_ServerForge doesn't change firewall or router settings.");
        if (s.Mode == HostingMode.Internet)
            lines.Add($"Internet players: forward UDP port {s.Port} on your router to this computer. Choosing Internet mode does not make the server reachable by itself; a server behind a router without forwarding is only listed, not joinable.");
        Diagnostics = string.Join("\n", lines);
    }
}

/// <summary>Every NicJK-only setting (those the upstream OpenJK source doesn't have), grouped by area.</summary>
public partial class NicJKConfigViewModel(AppServices services) : CvarPageViewModel(services)
{
    public override string Title => "NicJK Configuration";
    public override string Glyph => "✦";
    public override bool IsAvailable => Catalog is { } cat && cat.Manifest.Cvars.Any(cat.IsNicJKSetting);
    public override string? UnavailableReason => "The selected server's game isn't NicJK, or its NicJK build couldn't be identified.";

    private static readonly string[] Moves =
    [
        "g_ledgeGrab", "g_debugMelee", "g_expandedMelee", "g_forceBothSides", "g_bossMelee",
        "g_acrobaticAttacks", "g_spAttacks", "g_spForces", "g_forceCombo", "g_gripOpenSaber",
        "g_saberNoForceDrain", "g_pushPullKnockDown", "g_gripSpeedScale", "g_absorbScale", "g_ownSkeletons", "g_permodelanims"
    ];

    protected override IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat)
    {
        var settings = cat.Manifest.Cvars.Where(cat.IsNicJKSetting).ToList();
        yield return ("Movement, melee and Force powers", settings.Where(c => Moves.Contains(c.Name))
            .OrderBy(c => Array.IndexOf(Moves, c.Name)));
        foreach (var group in settings.Where(c => !Moves.Contains(c.Name)).GroupBy(c => c.Category)
                     .OrderBy(g => Array.IndexOf(Categorizer.Order, g.Key)))
            yield return (group.Key, group.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>Saber combat: pick the saber system (from the build's verified list) and tune saber settings.</summary>
public partial class SaberViewModel(AppServices services) : CvarPageViewModel(services)
{
    public override string Title => "Saber Combat";
    public override string Glyph => "⚔";
    public override bool IsAvailable => Catalog?.AvailableSaberSystems.Any() ?? false;
    public override string? UnavailableReason => "This game's build has no selectable saber systems that JA_ServerForge knows about. Saber settings are still in Advanced Cvars.";
    public ObservableCollection<SaberSystemItem> Systems { get; } = [];
    [ObservableProperty] private string _current = "";
    [ObservableProperty] private SaberSystemItem? _detail;

    protected override IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat)
    {
        var block = cat.Manifest.BlockModes.SelectMany(b => b.Cvars).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var systemCvars = cat.Manifest.SaberSystems.SelectMany(s => s.RequiresCvars).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var saber = cat.Manifest.Cvars.Where(c => c.Category == Categorizer.Saber && !block.Contains(c.Name) && !systemCvars.Contains(c.Name) && !c.IsReadOnly).ToList();
        yield return ("Saber settings", saber.Where(c => !c.Name.StartsWith("d_")).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase));
        yield return ("Saber debug and collision (d_ settings)", saber.Where(c => c.Name.StartsWith("d_")).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase));
    }

    protected override void AfterRefresh(GameCatalog cat, ServerInstance s)
    {
        Systems.Clear();
        var cur = cat.CurrentSaberSystem(n => s.Cvars.GetValueOrDefault(n));
        foreach (var sys in cat.AvailableSaberSystems)
            Systems.Add(new SaberSystemItem(sys, cat.ActivationFor(sys), sys == cur, this));
        Current = cur?.DisplayName ?? "unknown";
        Detail = Systems.FirstOrDefault(x => x.IsCurrent) ?? Systems.FirstOrDefault();
        // mark settings the jka_jk2_1.02 profile overrides while it is on
        if (cur?.ProfileOverrides.Count > 0)
        {
            var over = cur.ProfileOverrides.ToDictionary(o => o.Name, o => o.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var g in Groups) foreach (var e in g.Items)
                if (over.TryGetValue(e.Name, out var v)) e.Note = $"While {cur.DisplayName} is on, the game uses \"{v}\" instead of this value.";
        }
    }

    public void Activate(SaberSystemItem item)
    {
        if (Server is not { } s) return;
        foreach (var a in item.Activation) s.Cvars[a.Name] = a.Value;
        Services.Save();
        Services.Log($"Saber system for \"{s.Name}\": {item.Def.DisplayName}.");
        Refresh();
    }
}

public partial class SaberSystemItem(SaberSystemDef def, List<CvarAssignment> activation, bool isCurrent, SaberViewModel owner) : ViewModelBase
{
    public SaberSystemDef Def { get; } = def;
    public List<CvarAssignment> Activation { get; } = activation;
    public bool IsCurrent { get; } = isCurrent;
    public string Name => Def.DisplayName;
    public string Description => Def.Description;
    public List<string> Notes => Def.Notes;
    public string ActivationText => string.Join("\n", Activation.Select(a => $"set {a.Name} \"{a.Value}\""));
    public bool HasProfile => Def.ProfileOverrides.Count > 0;
    public string ProfileText => string.Join("\n", Def.ProfileOverrides.Select(o => $"{o.Name,-34} {o.Value}"));
    public string Sources => string.Join("; ", Def.Sources.Select(x => x.ToString()));
    [RelayCommand] private void Use() => owner.Activate(this);
    [RelayCommand] private void Show() => owner.Detail = this;
}

/// <summary>Blocking modes (Manual Block Button, automatic block tuning) the build has.</summary>
public partial class BlockViewModel(AppServices services) : CvarPageViewModel(services)
{
    public override string Title => "Manual Blocking";
    public override string Glyph => "⛨";
    public override bool IsAvailable => Catalog?.AvailableBlockModes.Any() ?? false;
    public override string? UnavailableReason => "This game's build has no blocking options that JA_ServerForge knows about.";
    public ObservableCollection<BlockModeItem> Modes { get; } = [];

    protected override IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat) => [];

    protected override void AfterRefresh(GameCatalog cat, ServerInstance s)
    {
        Modes.Clear();
        foreach (var m in cat.AvailableBlockModes)
        {
            var editors = m.Cvars.Select(cat.Find).Where(c => c != null && cat.PresenceOf(c.Name) != Presence.NotInBuild).Select(c => Editor(c!, cat, s)).ToList();
            Modes.Add(new BlockModeItem(m, editors));
        }
    }
}

public sealed class BlockModeItem(FeatureSection section, List<CvarEditorViewModel> editors)
{
    public string Title => section.Title;
    public string Description => section.Description;
    public List<string> Notes => section.Notes;
    public List<CvarEditorViewModel> Editors { get; } = editors;
    public string Sources => string.Join("; ", section.Sources.Select(x => x.ToString()));
}

/// <summary>One bit of a bitmask setting, shown as a checkbox.</summary>
public partial class BitItem(BitDef bit, BitmaskEditor owner) : ViewModelBase
{
    public BitDef Bit { get; } = bit;
    public string Label => Bit.Label;
    public string Tip => $"{Bit.Symbol} = bit {Bit.Bit} (value {Bit.Mask})";
    public bool IsChecked
    {
        get => owner.IsOn(Bit);
        set { owner.Set(Bit, value); OnPropertyChanged(); }
    }
    public void Notify() => OnPropertyChanged(nameof(IsChecked));
}

/// <summary>
/// A bitmask cvar as checkboxes. The bits come from the source enum (BitDef). For "...Disable" cvars a ticked
/// box means "allowed" (bit clear), which reads more naturally; the value written is the game's own.
/// </summary>
public partial class BitmaskEditor : ViewModelBase
{
    private readonly ServerInstance _server;
    private readonly Action _changed;
    public CvarInfo Info { get; }
    public bool Inverted { get; }
    public ObservableCollection<BitItem> Bits { get; } = [];
    public string Heading => Info.Label + (Inverted ? "  (ticked = allowed)" : "  (ticked = on)");
    public string Description => Info.Description ?? (Inverted ? "Each bit set in the value turns that entry off." : "Each bit set in the value turns that entry on.");
    [ObservableProperty] private string _valueText = "";

    public BitmaskEditor(CvarInfo info, List<BitDef> bits, ServerInstance server, Action changed)
    {
        Info = info; _server = server; _changed = changed;
        Inverted = info.Name.Contains("Disable", StringComparison.OrdinalIgnoreCase);
        foreach (var b in bits) Bits.Add(new BitItem(b, this));
        UpdateText();
    }

    private long Value
    {
        get => long.TryParse(_server.Cvars.GetValueOrDefault(Info.Name) ?? Info.Default, out var v) ? v : 0;
        set { _server.Cvars[Info.Name] = value.ToString(); UpdateText(); _changed(); }
    }

    public bool IsOn(BitDef b) => ((Value & b.Mask) != 0) != Inverted;
    public void Set(BitDef b, bool on)
    {
        bool bitSet = on != Inverted;
        Value = bitSet ? Value | b.Mask : Value & ~b.Mask;
    }

    private void UpdateText() => ValueText = $"{Info.Name} \"{Value}\"" + (_server.Cvars.ContainsKey(Info.Name) ? "" : "  (default)");

    [RelayCommand] private void All() { foreach (var b in Bits) Set(b.Bit, true); foreach (var b in Bits) b.Notify(); }
    [RelayCommand] private void None() { foreach (var b in Bits) Set(b.Bit, false); foreach (var b in Bits) b.Notify(); }
    [RelayCommand] private void Reset() { _server.Cvars.Remove(Info.Name); UpdateText(); _changed(); foreach (var b in Bits) b.Notify(); }
}

/// <summary>Force rules: bitmask settings over the Force power enum, then the other Force settings.</summary>
public partial class ForceViewModel(AppServices services) : CvarPageViewModel(services)
{
    public override string Title => "Force Rules";
    public override string Glyph => "✺";
    protected virtual string BitmaskKey => "forcepowers";
    protected virtual string CategoryName => Categorizer.Force;
    public ObservableCollection<BitmaskEditor> Bitmasks { get; } = [];
    public override bool IsAvailable => Catalog is { } c && (c.Manifest.Bitmasks.ContainsKey(BitmaskKey) || c.AvailableCvars.Any(x => x.Category == CategoryName));
    public override string? UnavailableReason => "This game's metadata has no such settings. Use Advanced Cvars.";

    protected override IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat)
    {
        // the ROTS fighters and the SWTOR Force powers have sections of their own
        yield return ($"Other {CategoryName.ToLowerInvariant()} settings", cat.Manifest.Cvars.Where(c => c.Category == CategoryName && c.Type != CvarType.Bitmask && !c.IsReadOnly && !RotsViewModel.Owns(c) && !SwtorViewModel.Owns(c)).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase));
    }

    protected override void AfterRefresh(GameCatalog cat, ServerInstance s)
    {
        Bitmasks.Clear();
        if (!cat.Manifest.Bitmasks.TryGetValue(BitmaskKey, out var bits)) return;
        foreach (var c in cat.AvailableCvars.Where(c => c.Type == CvarType.Bitmask && c.Bitmask == BitmaskKey))
            Bitmasks.Add(new BitmaskEditor(c, bits, s, () => Services.Save()));
    }
}

public partial class WeaponsViewModel(AppServices services) : ForceViewModel(services)
{
    public override string Title => "Weapon Rules";
    public override string Glyph => "✛";
    protected override string BitmaskKey => "weapons";
    protected override string CategoryName => Categorizer.Weapons;
}

/// <summary>The saber fighting of "Revenge of the Sith" (NicJK's g_rots* settings).</summary>
public partial class RotsViewModel(AppServices services) : CvarPageViewModel(services)
{
    public static bool Owns(CvarInfo c) => c.Name.StartsWith("g_rots", StringComparison.OrdinalIgnoreCase);
    public override string Title => "ROTS Saber Fighting";
    public override string Glyph => "⚔";
    public override bool IsAvailable => Catalog?.AvailableCvars.Any(Owns) ?? false;
    public override string? UnavailableReason => "This game's build doesn't have the fighters of Revenge of the Sith.";

    protected override IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat)
    {
        yield return ("Fighters of Revenge of the Sith", cat.Manifest.Cvars.Where(Owns).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>The Force powers of The Old Republic (NicJK's g_expandedforcepowers* settings).</summary>
public partial class SwtorViewModel(AppServices services) : CvarPageViewModel(services)
{
    private const string Main = "g_expandedforcepowers";
    public static bool Owns(CvarInfo c) => c.Name.StartsWith(Main, StringComparison.OrdinalIgnoreCase);
    public override string Title => "SWTOR Force Powers";
    public override string Glyph => "✺";
    public override bool IsAvailable => Catalog?.AvailableCvars.Any(Owns) ?? false;
    public override string? UnavailableReason => "This game's build doesn't have the SWTOR Force powers.";

    protected override IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat)
    {
        var all = cat.Manifest.Cvars.Where(Owns).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        yield return ("Which powers, and who may use them", all.Where(c => !IsStrength(c)));
        yield return ("Strength, cost and range", all.Where(IsStrength));
    }

    private static bool IsStrength(CvarInfo c) => c.Name.EndsWith("Scale", StringComparison.OrdinalIgnoreCase) || c.Name.EndsWith("Cooldown", StringComparison.OrdinalIgnoreCase);
}
