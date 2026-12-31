using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JA_ServerForge.App.Services;
using JA_ServerForge.Assets;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.MapManager;
using JA_ServerForge.Metadata;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.ViewModels;

/// <summary>One rule category on the setup page: a drop-down of its choices.</summary>
public partial class RuleRowViewModel : ViewModelBase
{
    private readonly SetupViewModel _page;
    private bool _loading;
    public RuleCategory Category { get; }
    public string Title => Category.Title;
    public ObservableCollection<RuleModule> Modules { get; } = [];
    [ObservableProperty] private RuleModule? _selected;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _values = "";
    [ObservableProperty] private bool _isCustom;
    public Type? DetailsPage { get; }
    public bool HasDetails => DetailsPage != null;

    public bool IsLoading => _loading;

    public RuleRowViewModel(SetupViewModel page, RuleCategory category, Type? detailsPage)
    {
        _page = page;
        Category = category;
        DetailsPage = detailsPage;
        foreach (var m in category.Modules) Modules.Add(m);
    }

    public void Load(ServerInstance s, Func<string, string?> defaultOf)
    {
        _loading = true;
        var match = RuleLibrary.Matching(s, Category, defaultOf);
        Selected = match;
        IsCustom = match == null;
        _loading = false;
        Describe(s);
    }

    private void Describe(ServerInstance s)
    {
        Description = IsCustom
            ? "Changed by hand: the values below are kept until you pick a choice."
            : Selected?.Description + (Selected?.Source is { } src ? $"  (from {src})" : "");
        var shown = Category.CvarNames.Where(n => s.Cvars.ContainsKey(n)).Select(n => $"{n} {s.Cvars[n]}").ToList();
        Values = shown.Count == 0 ? "Writes nothing: the game's own defaults apply." : string.Join("   ", shown);
    }

    partial void OnSelectedChanged(RuleModule? value)
    {
        if (_loading || value == null || _page.Server is not { } s) return;
        RuleLibrary.Apply(s, Category, value);
        IsCustom = false;
        Describe(s);
        _page.Changed($"{Category.Title}: {value.Title}.", Category.Id);
    }

    [RelayCommand] private void Details() => _page.OpenDetails(DetailsPage);
}

/// <summary>A choice in the bot list or map cycle drop-down.</summary>
public sealed record AddOnChoice(string Label, string? Value);

/// <summary>
/// The whole server on one page: its basics, one drop-down per rule category (game mode, saber system,
/// blocking, force powers, weapons, gameplay rules, server behaviour), and the optional bot list and map cycle.
/// </summary>
public partial class SetupViewModel : PageViewModel
{
    private readonly MainViewModel _main;
    private readonly ServerActions _actions;
    private bool _loading;
    public override string Title => "Server Setup";
    public override string Glyph => "⚙";
    public override bool NeedsServer => true;

    public ServerInstance? Server => Services.CurrentServer;
    [ObservableProperty] private ConsoleViewModel? _dockedConsole;
    [ObservableProperty] private bool _consoleExpanded;

    // The console is pinned above the setup scroll area. A new selection gets
    // a fresh command line so a partial command cannot go to another server.
    public void UpdateConsole()
    {
        DockedConsole?.Detach();
        DockedConsole = null;
        ConsoleExpanded = false;
        if (Server is not { } server || !Services.Processes.TryGetValue(server.Id, out var process)
            || process.State != ServerState.Running) return;
        var console = new ConsoleViewModel(Services, server) { Dialogs = Dialogs };
        console.Refresh();
        DockedConsole = console;
        ConsoleExpanded = true;
    }

    [RelayCommand]
    private void ToggleConsole()
    {
        if (DockedConsole != null) ConsoleExpanded = !ConsoleExpanded;
    }

    public ObservableCollection<GameInstallation> Installations { get; } = [];
    public ObservableCollection<AddOnChoice> Executables { get; } = [];
    [ObservableProperty] private AddOnChoice? _executable;
    [ObservableProperty] private string _engine = "";
    public HostingMode[] Modes { get; } = [HostingMode.Lan, HostingMode.Internet];
    public ObservableCollection<RuleRowViewModel> Rules { get; } = [];
    public ObservableCollection<AddOnChoice> BotLists { get; } = [];
    public ObservableCollection<AddOnChoice> Cycles { get; } = [];
    public ObservableCollection<string> Maps { get; } = [];
    /// <summary>What the start map box offers: the rotation's maps when there is a rotation, else every installed map.</summary>
    public ObservableCollection<string> StartMapChoices { get; } = [];
    [ObservableProperty] private string _startMapNote = "";
    public const string FallbackMap = ServerConfigBuilder.FallbackStartMap;
    private const string AutoCycle = "\u0001auto";

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private GameInstallation? _installation;
    [ObservableProperty] private HostingMode _mode;
    [ObservableProperty] private decimal _port;
    [ObservableProperty] private string _hostname = "";
    [ObservableProperty] private string _maxPlayers = "";
    [ObservableProperty] private string _joinPassword = "";
    [ObservableProperty] private string _rconPassword = "";
    [ObservableProperty] private AddOnChoice? _botList;
    [ObservableProperty] private AddOnChoice? _cycle;
    [ObservableProperty] private string _startMap = "";
    [ObservableProperty] private string _botInfo = "";
    [ObservableProperty] private string _cycleInfo = "";
    [ObservableProperty] private string _runState = "";

    // the editors shown inside the sections of the page
    public GeneralSettingsViewModel General { get; }
    public NicJKConfigViewModel NicJK { get; }
    public SaberViewModel Saber { get; }
    public RotsViewModel Rots { get; }
    public BlockViewModel Block { get; }
    public ForceViewModel Force { get; }
    public SwtorViewModel Swtor { get; }
    public WeaponsViewModel Weapons { get; }
    public BotManagerViewModel Bots { get; }
    public MapCyclesViewModel MapCycles { get; }
    public AdvancedViewModel Advanced { get; }

    // the preset drop-down of each section (null when the build has no choices for it)
    [ObservableProperty] private RuleRowViewModel? _gameModeRow;
    [ObservableProperty] private RuleRowViewModel? _limitsRow;
    [ObservableProperty] private RuleRowViewModel? _lightningRow;
    [ObservableProperty] private RuleRowViewModel? _saberRow;
    [ObservableProperty] private RuleRowViewModel? _rotsRow;
    [ObservableProperty] private RuleRowViewModel? _swtorRow;
    [ObservableProperty] private bool _hasRots;
    [ObservableProperty] private bool _hasSwtor;
    // the packs that NicJK's nicjk/tools makes from the player's own copies of the two games; without them the sections are grey
    [ObservableProperty] private bool _rotsReady;
    [ObservableProperty] private bool _swtorReady;
    [ObservableProperty] private string? _rotsHint;
    [ObservableProperty] private string? _swtorHint;
    [ObservableProperty] private string? _packsHint;
    [ObservableProperty] private bool _canStart = true;
    [ObservableProperty] private RuleRowViewModel? _blockingRow;
    [ObservableProperty] private RuleRowViewModel? _forceRow;
    [ObservableProperty] private RuleRowViewModel? _forceSidesRow;
    [ObservableProperty] private RuleRowViewModel? _weaponsRow;
    [ObservableProperty] private RuleRowViewModel? _rulesRow;
    [ObservableProperty] private RuleRowViewModel? _serverRow;
    [ObservableProperty] private bool _hasServer;
    [ObservableProperty] private bool _isNicJK;
    private bool _reloadQueued;

    public SetupViewModel(AppServices services, MainViewModel main, IEnumerable<PageViewModel> sections) : base(services)
    {
        _main = main;
        _actions = new ServerActions(services);
        var list = sections.ToList();
        General = (GeneralSettingsViewModel)list.Single(x => x.GetType() == typeof(GeneralSettingsViewModel));
        NicJK = (NicJKConfigViewModel)list.Single(x => x.GetType() == typeof(NicJKConfigViewModel));
        Saber = (SaberViewModel)list.Single(x => x.GetType() == typeof(SaberViewModel));
        Rots = (RotsViewModel)list.Single(x => x.GetType() == typeof(RotsViewModel));
        Block = (BlockViewModel)list.Single(x => x.GetType() == typeof(BlockViewModel));
        Force = (ForceViewModel)list.Single(x => x.GetType() == typeof(ForceViewModel));
        Swtor = (SwtorViewModel)list.Single(x => x.GetType() == typeof(SwtorViewModel));
        Weapons = (WeaponsViewModel)list.Single(x => x.GetType() == typeof(WeaponsViewModel));
        Bots = (BotManagerViewModel)list.Single(x => x.GetType() == typeof(BotManagerViewModel));
        MapCycles = (MapCyclesViewModel)list.Single(x => x.GetType() == typeof(MapCyclesViewModel));
        Advanced = (AdvancedViewModel)list.Single(x => x.GetType() == typeof(AdvancedViewModel));
        // an edit in any editor updates the preset drop-downs (once per burst of saves)
        services.Changed += () =>
        {
            if (_reloadQueued) return;
            _reloadQueued = true;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _reloadQueued = false;
                if (Server is { } s && Services.CurrentInstallation is { } i)
                    foreach (var r in Rules) if (!r.IsLoading) r.Load(s, n => Services.Catalog(i).Find(n)?.Default);
                foreach (var page in new CvarPageViewModel[] { General, NicJK, Saber, Rots, Force, Swtor, Weapons, Advanced })
                    foreach (var editor in page.Groups.SelectMany(g => g.Items)) editor.SyncValue();
                Describe();
            }, Avalonia.Threading.DispatcherPriority.Background);
        };
    }

    public static string SectionIdFor(Type page) => page.Name switch
    {
        nameof(GeneralSettingsViewModel) => "limits",
        nameof(SaberViewModel) => "saber",
        nameof(RotsViewModel) => "rots",
        nameof(SwtorViewModel) => "swtor",
        nameof(BlockViewModel) => "blocking",
        nameof(ForceViewModel) => "force",
        nameof(WeaponsViewModel) => "weapons",
        nameof(NicJKConfigViewModel) => "nicjk",
        nameof(BotManagerViewModel) => "bots",
        nameof(MapCyclesViewModel) => "mapcycle",
        nameof(AdvancedViewModel) => "advanced",
        _ => "server",
    };

    private PageViewModel? BodyFor(string category) => category switch
    {
        "limits" => General,
        "saber" => Saber,
        "rots" => Rots,
        "swtor" => Swtor,
        "blocking" => Block,
        "force" => Force,
        "weapons" => Weapons,
        "rules" => NicJK,
        _ => null,
    };

    private void RefreshPacks()
    {
        var inst = HasServer ? Services.CurrentInstallation : null;
        RotsHint = HasRots && inst != null ? GamePacks.Hint(GamePacks.Missing(inst, [GamePacks.Rots])) : null;
        SwtorHint = HasSwtor && inst != null ? GamePacks.Hint(GamePacks.Missing(inst, [GamePacks.Swtor])) : null;
        RotsReady = RotsHint == null;
        SwtorReady = SwtorHint == null;
        PacksHint = Server is { } s ? Services.MissingPacks(s) : null;
        CanStart = PacksHint == null;
    }

    public override void Refresh()
    {
        _loading = true;
        Rules.Clear(); BotLists.Clear(); Cycles.Clear();
        GameModeRow = LimitsRow = LightningRow = SaberRow = RotsRow = SwtorRow = BlockingRow = ForceRow = ForceSidesRow = WeaponsRow = RulesRow = ServerRow = null;
        HasServer = Server != null && Services.CurrentInstallation != null;
        IsNicJK = HasServer && NicJK.IsAvailable;
        HasRots = HasServer && Rots.IsAvailable;
        HasSwtor = HasServer && Swtor.IsAvailable;
        RefreshPacks();
        Executables.Clear();
        Engine = "";
        if (Services.CurrentInstallation is { } game)
        {
            var paths = new List<string> { game.DedicatedExe };
            paths.AddRange(Services.State.Installations.Where(i => i.RootPath == game.RootPath).Select(i => i.DedicatedExe));
            try { paths.AddRange(InstallationDetector.FindDedicatedExecutables(game.RootPath)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status = ex.Message; }
            foreach (var path in paths.Where(p => p.Length > 0).Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal))
                Executables.Add(new AddOnChoice(Path.GetFileName(path), path));
            Executable = Executables.FirstOrDefault(x => x.Value == game.DedicatedExe);
            Engine = IsNicJK ? "NicJK" : "Base JKA settings";
        }
        foreach (var p in new PageViewModel[] { General, NicJK, Saber, Rots, Block, Force, Swtor, Weapons, Bots, MapCycles, Advanced })
        {
            if (!HasServer) break;
            try { p.Refresh(); }
            catch (Exception ex) { Services.Log($"{p.Title}: {ex.Message}"); }
        }
        Installations.Clear();
        foreach (var i in Services.State.Installations) Installations.Add(i);
        var s = Server;
        var inst = Services.CurrentInstallation;
        if (s == null) { _loading = false; return; }
        Name = s.Name; Installation = inst; Mode = s.Mode; Port = s.Port;
        Hostname = s.Cvars.GetValueOrDefault("sv_hostname") ?? "";
        MaxPlayers = s.Cvars.GetValueOrDefault("sv_maxclients") ?? "";
        JoinPassword = Services.Secret(s, "g_password") ?? "";
        RconPassword = Services.Secret(s, "rconpassword") ?? "";
        LoadStartMap(s);
        if (inst != null)
        {
            var catalog = Services.Catalog(inst);
            var lib = RuleLibrary.Load(catalog, Services.UserRulesetsPath, out var rulesError);
            if (rulesError != null) Status = rulesError;
            foreach (var c in lib.Categories)
            {
                var row = new RuleRowViewModel(this, c, DetailsFor(c.Id));
                row.Load(s, n => catalog.Find(n)?.Default);
                Rules.Add(row);
                switch (c.Id)
                {
                    case "gamemode": GameModeRow = row; break;
                    case "limits": LimitsRow = row; break;
                    case "lightning": LightningRow = row; break;
                    case "saber": SaberRow = row; break;
                    case "rots": RotsRow = row; break;
                    case "swtor": SwtorRow = row; break;
                    case "blocking": BlockingRow = row; break;
                    case "force": ForceRow = row; break;
                    case "forcesides": ForceSidesRow = row; break;
                    case "weapons": WeaponsRow = row; break;
                    case "rules": RulesRow = row; break;
                    case "server": ServerRow = row; break;
                }
            }
            BotLists.Add(new AddOnChoice("No bots", null));
            foreach (var f in BotManagerViewModel.FindListFiles(inst).Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase))
                BotLists.Add(new AddOnChoice(f!, f));
            if (s.BotListFile != null && !BotLists.Any(b => string.Equals(b.Value, s.BotListFile, StringComparison.OrdinalIgnoreCase)))
                BotLists.Add(new AddOnChoice(s.BotListFile + " (not found)", s.BotListFile));
            BotList = BotLists.FirstOrDefault(b => string.Equals(b.Value, s.BotListFile, StringComparison.OrdinalIgnoreCase)) ?? BotLists[0];
            _ = LoadMapsAsync(inst);
        }
        Cycles.Add(new AddOnChoice("No rotation (stay on the start map)", null));
        Cycles.Add(new AddOnChoice("Automatic: every installed map for the game mode", AutoCycle));
        foreach (var c in Services.State.MapCycles) Cycles.Add(new AddOnChoice($"{c.Name} ({c.Entries.Count} maps)", c.Name));
        if (s.MapCycle != null && !Services.State.MapCycles.Any(c => c.Name == s.MapCycle.Name))
            Cycles.Add(new AddOnChoice($"{s.MapCycle.Name} ({s.MapCycle.Entries.Count} maps, this server only)", s.MapCycle.Name));
        Cycle = s.MapCycle == null && s.AutoMapCycle ? Cycles[1]
              : Cycles.FirstOrDefault(c => c.Value != null && c.Value != AutoCycle && c.Value == s.MapCycle?.Name) ?? Cycles[0];
        LoadStartMap(s);
        _loading = false;
        Describe();
    }

    private async Task LoadMapsAsync(GameInstallation inst)
    {
        try
        {
            var r = await Services.Maps(inst);
            if (inst != Services.CurrentInstallation) return;
            Maps.Clear();
            foreach (var m in r.Maps.Where(m => m.Types.Count > 0).Select(m => m.Name)) Maps.Add(m);
            if (Server is { } s) { bool was = _loading; _loading = true; LoadStartMap(s); _loading = was; }
        }
        catch (Exception) { }
    }

    private static Type? DetailsFor(string category) => category switch
    {
        "limits" => typeof(GeneralSettingsViewModel),
        "saber" => typeof(SaberViewModel),
        "rots" => typeof(RotsViewModel),
        "swtor" => typeof(SwtorViewModel),
        "blocking" => typeof(BlockViewModel),
        "force" => typeof(ForceViewModel),
        "weapons" => typeof(WeaponsViewModel),
        "rules" => typeof(AdvancedViewModel),
        _ => null,
    };

    public void OpenDetails(Type? page) { if (page != null) _main.Navigate(page); }

    private void Describe()
    {
        var s = Server;
        if (s == null) return;
        BotInfo = s.BotListFile == null ? "The server starts without bots." : $"Runs exec {s.BotListFile} after the map loads.";
        CycleInfo = s.MapCycle is { } c
            ? $"{string.Join(" → ", c.Entries.Take(6).Select(e => e.Map))}{(c.Entries.Count > 6 ? $" … ({c.Entries.Count} maps)" : "")}"
            : s.AutoMapCycle ? "The game picks the next installed map for the game mode after each match."
            : "The server stays on its start map.";
        RunState = Services.Processes.TryGetValue(s.Id, out var p) ? p.State.ToString() : "Stopped";
    }

    public void Changed(string what, string? category = null)
    {
        Services.Save();
        Status = what + " Save the cfg to write it.";
        if (category != null && BodyFor(category) is { } body)
        {
            try { body.Refresh(); } catch (Exception ex) { Services.Log($"{body.Title}: {ex.Message}"); }
        }
    }

    [RelayCommand] private void Jump(string section) => _main.JumpTo(section);

    [RelayCommand]
    private void NewServer()
    {
        var inst = Services.CurrentInstallation ?? ServerPresets.PreferredForVanilla(Services.State.Installations);
        if (inst == null) { _main.Navigate<InstallationsViewModel>(); return; }
        var s = ServerPresets.Vanilla(inst, Services.Catalog(inst));
        s.Name = $"Server {Services.State.Servers.Count + 1}";
        s.Port = Services.State.SharedServerPort;
        Services.State.Servers.Add(s);
        Services.Save();
        Services.Log($"Created \"{s.Name}\" with Base JKA's settings on port {s.Port}.");
        _main.ReloadServers();
        _main.CurrentServer = s;
    }

    [RelayCommand]
    private void DuplicateServer()
    {
        if (Server is not { } src) return;
        var copy = ServerPresets.CopyOf(src, src.Name + " (copy)");
        copy.Port = Services.State.SharedServerPort;
        Services.State.Servers.Add(copy);
        foreach (var (k, v) in Services.Storage.Secrets.AllFor(src.Id)) Services.Storage.Secrets.Set(copy.Id, k, v);
        Services.Save();
        Services.Log($"Duplicated \"{src.Name}\" on port {copy.Port}.");
        _main.ReloadServers();
        _main.CurrentServer = copy;
    }

    [RelayCommand]
    private async Task DeleteServer()
    {
        if (Server is not { } s) return;
        if (Services.Processes.TryGetValue(s.Id, out var p) && p.State is ServerState.Running or ServerState.Starting)
        { await Dialogs.MessageAsync("Running", "Stop the server before deleting it."); return; }
        if (!await Dialogs.ConfirmAsync("Delete server", $"Remove \"{s.Name}\" from JA_ServerForge?\n\nIts cfg file in the game folder is not deleted.", "Remove")) return;
        Services.State.Servers.Remove(s);
        Services.Storage.Secrets.RemoveServer(s.Id);
        Services.Save();
        _main.ReloadServers();
    }

    private void Edit(Action<ServerInstance> a, string? what = null)
    {
        if (_loading || Server is not { } s) return;
        a(s);
        Services.Save();
        if (what != null) Status = what;
        Describe();
    }

    partial void OnNameChanged(string value) => Edit(s => s.Name = value.Trim().Length > 0 ? value.Trim() : s.Name);
    partial void OnModeChanged(HostingMode value) => Edit(s => s.Mode = value);
    partial void OnPortChanged(decimal value) => Edit(s => s.Port = (int)value);
    partial void OnHostnameChanged(string value) => SetCvar("sv_hostname", value, true);
    partial void OnMaxPlayersChanged(string value)
    {
        if (value.Trim().Length == 0) { SetCvar("sv_maxclients", "", false); return; }
        if (int.TryParse(value, out var n) && n is >= 1 and <= 64) SetCvar("sv_maxclients", n.ToString(), false);
        else if (!_loading) Status = "Max players must be 1 to 64.";
    }
    partial void OnJoinPasswordChanged(string value) => SetSecret("g_password", value);
    partial void OnRconPasswordChanged(string value) => SetSecret("rconpassword", value);
    /// <summary>
    /// With a rotation the start map is the rotation's starting step, picked from its own maps; without one it is
    /// the server's start map, mp/ffa1 when none is set.
    /// </summary>
    private void LoadStartMap(ServerInstance s)
    {
        bool was = _loading;
        _loading = true;
        StartMapChoices.Clear();
        if (s.MapCycle is { Entries.Count: > 0 } c)
        {
            foreach (var m in c.Entries.Select(e => e.Map).Distinct(StringComparer.OrdinalIgnoreCase)) StartMapChoices.Add(m);
            StartMap = c.Entries[Math.Clamp(c.StartIndex, 0, c.Entries.Count - 1)].Map;
            StartMapNote = $"The rotation \"{c.Name}\" starts here and continues in its order. Pick one of its maps.";
        }
        else
        {
            foreach (var m in Maps) StartMapChoices.Add(m);
            StartMap = string.IsNullOrWhiteSpace(s.StartMap) ? FallbackMap : s.StartMap;
            StartMapNote = s.AutoMapCycle
                ? "The game starts here, then cycles through every installed map that supports the game mode."
                : $"No rotation: the server loads this map and stays on it ({FallbackMap} when left empty).";
        }
        _loading = was;
    }

    partial void OnStartMapChanged(string value)
    {
        if (_loading || Server is not { } s) return;
        var map = value.Trim();
        if (s.MapCycle is { Entries.Count: > 0 } c)
        {
            int i = c.Entries.FindIndex(e => e.Map.Equals(map, StringComparison.OrdinalIgnoreCase));
            if (i < 0) { if (map.Length > 0) Status = $"{map} isn't in the rotation \"{c.Name}\"; pick one of its maps."; return; }
            c.StartIndex = i;
            Services.Save();
            Status = $"The rotation starts at step {i + 1}, {c.Entries[i].Map}.";
        }
        else Edit(x => x.StartMap = map.Length == 0 ? null : map);
    }

    partial void OnInstallationChanged(GameInstallation? value)
    {
        if (_loading || value == null || Server is not { } s || s.InstallationId == value.Id) return;
        SwitchGame(s, value);
    }

    partial void OnExecutableChanged(AddOnChoice? value)
    {
        if (!_loading && value?.Value is string path) ChooseExecutable(path);
    }

    [RelayCommand]
    private async Task BrowseExecutable()
    {
        var path = await Dialogs.PickFileAsync("Select a dedicated server", Services.CurrentInstallation?.RootPath,
            ("Dedicated server", OperatingSystem.IsWindows() ? ["*.exe"] : ["*"]));
        if (path != null) ChooseExecutable(path);
    }

    private void ChooseExecutable(string path)
    {
        try
        {
            var game = Services.CurrentInstallation ?? new GameInstallation { RootPath = Path.GetDirectoryName(path)! };
            var next = InstallationDetector.ForExecutable(game, path, Services.State.Installations);
            if (Server is { } s)
            {
                if (next != game) SwitchGame(s, next);
                return;
            }
            if (!Directory.Exists(next.BasePath))
            {
                Status = "Choose a server beside the base folder or add the game in Tools → Game Installations.";
                return;
            }
            if (!Services.State.Installations.Contains(next)) Services.State.Installations.Add(next);
            var first = ServerPresets.Vanilla(next, Services.Catalog(next));
            Services.State.Servers.Add(first);
            Services.EnsurePresets();
            Services.Save();
            _main.ReloadServers();
            _main.CurrentServer = first;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = ex.Message;
            Refresh();
        }
    }

    private void SwitchGame(ServerInstance server, GameInstallation game)
    {
        if (Services.Processes.TryGetValue(server.Id, out var proc) && proc.Pid != null)
        {
            Status = "Stop this server before changing its executable.";
            Refresh();
            return;
        }
        var selected = Services.SelectInstallation(server, game);
        _main.ReloadServers();
        if (_main.CurrentServer == selected) Refresh();
        else _main.CurrentServer = selected;
        Services.Log($"Dedicated server selected for {selected.Name} — {game.DedicatedExe}");
    }

    partial void OnBotListChanged(AddOnChoice? value) =>
        Edit(s => s.BotListFile = value?.Value, value?.Value == null ? "No bots." : $"Bot list: {value.Value}.");

    partial void OnCycleChanged(AddOnChoice? value)
    {
        if (_loading || Server is not { } s) return;
        s.AutoMapCycle = value?.Value == AutoCycle;
        if (value?.Value == null || value.Value == AutoCycle) s.MapCycle = null;
        else if (Services.State.MapCycles.FirstOrDefault(c => c.Name == value.Value) is { } saved)
            s.MapCycle = Profiles.AppStorage.CloneServer(new ServerInstance { MapCycle = saved }).MapCycle;
        Services.Save();
        Status = value?.Value == null ? "No map rotation." : s.AutoMapCycle ? "Automatic map cycle (g_autoMapCycle 1)." : $"Map rotation: {value.Value}.";
        LoadStartMap(s);
        Describe();
    }

    private void SetCvar(string name, string value, bool isText)
    {
        if (_loading || Server is not { } s) return;
        if (Configuration.CfgSyntax.ValidateValue(value, isText) is string err) { Status = err; return; }
        if (value.Length == 0) s.Cvars.Remove(name); else s.Cvars[name] = value;
        Services.Save();
    }

    private void SetSecret(string name, string value)
    {
        if (_loading || Server is not { } s) return;
        if (Configuration.CfgSyntax.ValidateValue(value, false) is string err || value.Contains(' ')) { Status = "Passwords can't contain spaces, quotes or ;"; return; }
        Services.Storage.Secrets.Set(s.Id, name, value);
    }

    [RelayCommand]
    private async Task ImportRotation()
    {
        var inst = Services.CurrentInstallation;
        var path = await Dialogs.PickFileAsync("Import a map rotation from a cfg", inst?.BasePath, ("Config files", ["*.cfg"]));
        if (path == null) return;
        var cycle = MapCycle.Import(Configuration.CfgDocument.Load(path));
        if (cycle == null) { await Dialogs.MessageAsync("No rotation", "That file has no map rotation (set ... \"map ...; set nextmap vstr ...\" steps started by vstr)."); return; }
        var name = await Dialogs.PromptAsync("Rotation name", "Name for the rotation:", Path.GetFileNameWithoutExtension(path));
        if (string.IsNullOrWhiteSpace(name)) return;
        cycle.Name = name.Trim();
        Services.State.MapCycles.RemoveAll(c => c.Name == cycle.Name);
        Services.State.MapCycles.Add(cycle);
        if (Server is { } s) s.MapCycle = cycle;
        Services.Save();
        Refresh();
        Status = $"Imported the rotation \"{cycle.Name}\" ({cycle.Entries.Count} maps) and picked it for this server.";
    }

    // ---- editing in Notepad

    /// <summary>Opens the rule choices (rulesets.json) in Notepad. The first time, the built-in file is copied to
    /// the program's data folder; from then on that copy is used. Saving it reloads the choices.</summary>
    [RelayCommand]
    private void EditRules()
    {
        string path = Services.UserRulesetsPath;
        if (!File.Exists(path)) File.WriteAllText(path, RuleLibrary.PackagedJson());
        Services.WatchFile(path, () => { Refresh(); Status ??= "Reloaded the rule choices from rulesets.json."; });
        Status = AppServices.OpenInEditor(path) ? $"Editing {path}. Save it to reload the choices; delete it to go back to the built-in ones." : "Couldn't open Notepad.";
    }

    /// <summary>Opens the selected bot list file in Notepad.</summary>
    [RelayCommand]
    private void EditBotList()
    {
        if (BotList?.Value is not { } file || Services.CurrentInstallation is not { } inst) { Status = "Pick a bot list first."; return; }
        var path = inst.SearchFolders.Reverse().Select(f => Path.Combine(f, file)).FirstOrDefault(File.Exists);
        if (path == null) { Status = $"{file} wasn't found in the game folders."; return; }
        Services.Storage.Backups.BackupForEdit(path);
        Status = AppServices.OpenInEditor(path) ? $"Editing {path} (a backup was made first)." : "Couldn't open Notepad.";
    }

    /// <summary>Writes the selected rotation to a cfg file, opens it in Notepad, and reads it back on each save.</summary>
    [RelayCommand]
    private void EditCycleFile()
    {
        if (Server is not { } s) return;
        var cycle = Cycle?.Value is { } n && n != AutoCycle ? Services.State.MapCycles.FirstOrDefault(c => c.Name == n) ?? s.MapCycle : null;
        if (cycle == null) { Status = "Pick a rotation first."; return; }
        string dir = Path.Combine(Services.Storage.Root, "rotations");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, ServerInstance.SafeFilePart(cycle.Name) + ".cfg");
        var lines = new List<string>
        {
            $"// Rotation \"{cycle.Name}\" for JA_ServerForge. Edit the steps and save; the program reads the file back.",
            "// Each step: set <name> \"[set g_gametype N; set <cvar> <value>; ...] map <map>; set nextmap vstr <next step>\"",
            "// The vstr line at the end picks the first step.",
        };
        lines.AddRange(cycle.ToCfgLines());
        var content = string.Join(Environment.NewLine, lines) + Environment.NewLine;
        var backups = Services.Storage.Backups;
        if (backups.SafeWrite(path, content, "Preparing rotation for editing", keepByPath: true) == null)
            backups.BackupForEdit(path);
        string name = cycle.Name;
        Services.WatchFile(path, () =>
        {
            var read = MapCycle.Import(Configuration.CfgDocument.Load(path));
            if (read == null) { Status = $"{Path.GetFileName(path)} has no rotation in it now; nothing was changed."; return; }
            read.Name = name;
            int i = Services.State.MapCycles.FindIndex(c => c.Name == name);
            if (i >= 0) Services.State.MapCycles[i] = read; else Services.State.MapCycles.Add(read);
            foreach (var srv in Services.State.Servers.Where(x => x.MapCycle?.Name == name)) srv.MapCycle = read;
            Services.Save();
            Refresh();
            Status = $"Read \"{name}\" back from Notepad: {read.Entries.Count} maps.";
        });
        Status = AppServices.OpenInEditor(path) ? $"Editing {path}. Save it to update the rotation." : "Couldn't open Notepad.";
    }

    /// <summary>Opens this server's saved cfg file in Notepad.</summary>
    [RelayCommand]
    private void OpenCfg()
    {
        if (Server is not { } s || Services.CurrentInstallation is not { } inst) return;
        string path = ServerConfigBuilder.ConfigPath(s, inst, s.IsolatedHome ? Services.Storage.InstanceHome(s) : null);
        if (!File.Exists(path)) { Status = "The cfg hasn't been saved yet: use Save cfg first."; return; }
        Status = AppServices.OpenInEditor(path)
            ? $"Editing {path}. Lines you add outside the JA_ServerForge block are kept when the program saves again."
            : "Couldn't open Notepad.";
    }

    [RelayCommand] private void EditBots() => _main.Navigate<BotManagerViewModel>();
    [RelayCommand] private void EditCycle() => _main.Navigate<MapCyclesViewModel>();
    [RelayCommand]
    private async Task ResetDefaults()
    {
        if (Server is not { } current || Services.InstallationOf(current) is not { } inst) return;
        if (Services.Processes.TryGetValue(current.Id, out var process) && process.Pid != null)
        {
            await Dialogs.MessageAsync("Reset to defaults", "Stop this server before resetting its settings.");
            return;
        }

        var file = ServerPresetLibrary.Load();
        var presetName = current.PresetId == null ? ServerPresets.VanillaName
            : file.Presets.FirstOrDefault(p => p.Id == current.PresetId)?.Name;
        var catalog = Services.Catalog(inst);
        ServerInstance fresh;
        try
        {
            fresh = ServerPresetLibrary.DefaultsFor(current, file, inst, catalog,
                RuleLibrary.Load(catalog, Services.UserRulesetsPath, out _));
        }
        catch (InvalidOperationException ex)
        {
            await Dialogs.MessageAsync("Reset to defaults", ex.Message);
            return;
        }

        if (!await Dialogs.ConfirmAsync("Reset to defaults",
            $"Restore {presetName} on \"{current.Name}\"?\n\nSaving the preview replaces this server’s rules, bots, maps, custom commands and CFG. The old CFG is backed up. Its name, network mode, port, passwords and file location stay the same.",
            "Preview reset")) return;
        if (!await _actions.PreviewAndSaveAsync(fresh, Dialogs, replaceExisting: true)) return;

        int index = Services.State.Servers.IndexOf(current);
        if (index < 0) return;
        Services.State.Servers[index] = fresh;
        Services.Save();
        _main.ReloadServers();
        _main.CurrentServer = fresh;
        Status = $"Restored {presetName} and wrote {fresh.EffectiveConfigFileName}.";
    }

    [RelayCommand] private async Task PreviewSave() { if (Server is { } s) await _actions.PreviewAndSaveAsync(s, Dialogs); }
    [RelayCommand] private async Task Start() { if (Server is { } s) { await _actions.StartAsync(s, Dialogs); Describe(); } }
    [RelayCommand] private async Task Stop() { if (Server is { } s) { await _actions.StopAsync(s); Describe(); } }
}
