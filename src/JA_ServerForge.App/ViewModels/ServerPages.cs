using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JA_ServerForge.App.Services;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;
using JA_ServerForge.Profiles;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.ViewModels;

/// <summary>A row on the dashboard: one server and its live state.</summary>
public partial class ServerRowViewModel(ServerInstance server, AppServices services) : ViewModelBase
{
    public ServerInstance Server { get; } = server;
    public string Name => Server.Name;
    public GameInstallation? Installation => services.InstallationOf(Server);
    public string Game => Installation is { } i ? $"{AdapterRegistry.Get(i.AdapterId).DisplayName}" + (i.ModDir != null ? $" ({i.ModDir})" : "") : "no game selected";
    public string Exe => Installation?.DedicatedExe is { Length: > 0 } e ? Path.GetFileName(e) : "-";
    public string Folder => Installation?.RootPath ?? "-";
    public string Mode => Server.Mode == HostingMode.Internet ? "Internet" : "LAN";
    public string MaxClients => Server.Cvars.GetValueOrDefault("sv_maxclients") ?? "default";
    public int Port => Server.Port;
    public string Profile => Server.ProfileName ?? "-";
    private ServerProcess? Proc => services.Processes.GetValueOrDefault(Server.Id);
    public string State => Proc?.State.ToString() ?? "Stopped";
    public string StateText => Proc?.State switch
    {
        ServerState.Running => "Running",
        ServerState.Starting => "Starting",
        ServerState.Stopping => "Stopping",
        ServerState.Crashed => "Crashed",
        ServerState.FailedToStart => "Failed to start",
        _ => "Stopped",
    };
    public bool IsRunning => Proc?.State is ServerState.Running or ServerState.Starting;
    public string Pid => Proc?.Pid?.ToString() ?? "-";
    public string Uptime => Proc is { } p && p.Uptime > TimeSpan.Zero ? $"{(int)p.Uptime.TotalHours:00}:{p.Uptime.Minutes:00}:{p.Uptime.Seconds:00}" : "-";
    public string Map => Proc?.CurrentMap ?? Server.MapCycle?.Entries.FirstOrDefault()?.Map ?? Server.StartMap ?? "-";
    public string? LastError => Proc?.LastError;
    public string? MissingPacks => services.MissingPacks(Server);
    public bool CanStart => MissingPacks == null;
    public double Opacity => CanStart ? 1 : 0.5;
    public bool HasError => !string.IsNullOrEmpty(LastError);

    public void Tick()
    {
        foreach (var p in new[] { nameof(State), nameof(StateText), nameof(IsRunning), nameof(Pid), nameof(Uptime), nameof(Map), nameof(LastError), nameof(HasError), nameof(Name), nameof(Game), nameof(Mode), nameof(Port), nameof(MaxClients), nameof(Exe) })
            OnPropertyChanged(p);
    }
}

public partial class DashboardViewModel : PageViewModel
{
    private readonly MainViewModel _main;
    private readonly ServerActions _actions;
    private readonly DispatcherTimer _timer;
    public override string Title => "Dashboard";
    public override string Glyph => "◈";
    public ObservableCollection<ServerRowViewModel> Rows { get; } = [];
    public ObservableCollection<string> Activity { get; } = [];
    [ObservableProperty] private ServerRowViewModel? _selected;

    public DashboardViewModel(AppServices services, MainViewModel main) : base(services)
    {
        _main = main;
        _actions = new ServerActions(services);
        lock (services.Activity) foreach (var l in Enumerable.Reverse(services.Activity)) Activity.Add(l);   // what happened before the window opened
        services.ActivityAdded += l => Dispatcher.UIThread.Post(() => { Activity.Insert(0, l); if (Activity.Count > 200) Activity.RemoveAt(Activity.Count - 1); });
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => { foreach (var r in Rows) r.Tick(); });
        _timer.Start();
    }

    public override void Refresh()
    {
        Rows.Clear();
        foreach (var s in Services.State.Servers.Where(Services.IsOffered)) Rows.Add(new ServerRowViewModel(s, Services));
        Selected = Rows.FirstOrDefault(r => r.Server == Services.CurrentServer) ?? Rows.FirstOrDefault();
    }

    partial void OnSelectedChanged(ServerRowViewModel? value)
    {
        if (value != null && _main.CurrentServer != value.Server) _main.CurrentServer = value.Server;
    }

    [RelayCommand]
    private async Task Start(ServerRowViewModel? row)
    {
        if ((row ?? Selected) is not { } target) return;
        if (await _actions.StartAsync(target.Server, Dialogs))
        {
            _main.CurrentServer = target.Server;
            _main.JumpTo("server");
        }
        target.Tick();
    }
    [RelayCommand] private async Task Stop(ServerRowViewModel? row) { if ((row ?? Selected) is { } r) { await _actions.StopAsync(r.Server); r.Tick(); } }
    [RelayCommand] private async Task Restart(ServerRowViewModel? row) { if ((row ?? Selected) is { } r) { await _actions.RestartAsync(r.Server, Dialogs); r.Tick(); } }
    [RelayCommand] private void OpenFolder(ServerRowViewModel? row) { if ((row ?? Selected)?.Installation is { } i) AppServices.OpenFolder(i.ModPath ?? i.BasePath); }
    [RelayCommand] private async Task EditConfig(ServerRowViewModel? row) { if ((row ?? Selected) is { } r) await _actions.PreviewAndSaveAsync(r.Server, Dialogs); }
    [RelayCommand] private void ViewConsole(ServerRowViewModel? row) { if ((row ?? Selected) is { } r) { _main.CurrentServer = r.Server; _main.Navigate<ConsoleViewModel>(); } }
    [RelayCommand]
    private void Duplicate(ServerRowViewModel? row)
    {
        if ((row ?? Selected) is not { } r) return;
        var copy = AppStorage.CloneServer(r.Server);
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = r.Server.Name + " (copy)";
        copy.ConfigFileName = "";
        copy.Port = Services.State.SharedServerPort;
        Services.State.Servers.Add(copy);
        foreach (var (k, v) in Services.Storage.Secrets.AllFor(r.Server.Id)) Services.Storage.Secrets.Set(copy.Id, k, v);
        Services.Save();
        Services.Log($"Duplicated \"{r.Server.Name}\" as \"{copy.Name}\" on port {copy.Port}.");
        _main.ReloadServers();
        Refresh();
    }

    /// <summary>A new server with base JKA's settings, opened in Server Setup.</summary>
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
        _main.Navigate<SetupViewModel>();
    }

}

/// <summary>Where a new server's settings come from: base JKA defaults, the last used server or a saved profile.</summary>
public sealed record StartChoice(string Label, string Description, ServerInstance? Source, string? SecretsFromServerId, string? AdapterId = null, string? ModDir = null);

/// <summary>Server instances: create (with a short wizard), edit the basics, delete.</summary>
public partial class ServersViewModel : PageViewModel
{
    private readonly MainViewModel _main;
    private readonly ServerActions _actions;
    public override string Title => "Server Instances";
    public override string Glyph => "▤";
    public ObservableCollection<ServerInstance> Servers { get; } = [];
    public ObservableCollection<GameInstallation> Installations { get; } = [];
    public HostingMode[] Modes { get; } = [HostingMode.Lan, HostingMode.Internet];
    public string[] ConfigFolders { get; } = ["mod", "base", "home"];

    [ObservableProperty] private ServerInstance? _selected;
    [ObservableProperty] private GameInstallation? _selectedInstallation;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private HostingMode _mode = HostingMode.Lan;
    [ObservableProperty] private decimal _port = ServerInstance.DefaultPort;
    [ObservableProperty] private string _configFileName = "";
    [ObservableProperty] private string _configFolder = "home";
    [ObservableProperty] private bool _isolatedHome = true;
    [ObservableProperty] private string _startMap = "";
    [ObservableProperty] private string _botListFile = "";
    [ObservableProperty] private string _extraArguments = "";
    [ObservableProperty] private bool _useRcon = true;
    [ObservableProperty] private string _commandLine = "";
    [ObservableProperty] private string _configPath = "";
    [ObservableProperty] private string _portStatus = "";
    // wizard
    [ObservableProperty] private bool _wizardOpen;
    [ObservableProperty] private int _wizardStep;
    [ObservableProperty] private string _wizName = "My Jedi Academy server";
    [ObservableProperty] private GameInstallation? _wizInstallation;
    [ObservableProperty] private HostingMode _wizMode = HostingMode.Lan;
    [ObservableProperty] private string _wizMaxPlayers = "16";
    [ObservableProperty] private string _wizHostname = "My Jedi Academy server";
    [ObservableProperty] private string _wizPassword = "";
    [ObservableProperty] private string _wizRcon = "";
    [ObservableProperty] private EnumChoice? _wizGametype;
    [ObservableProperty] private string _wizMap = "mp/ffa1";
    [ObservableProperty] private StartChoice? _wizStartFrom;
    public ObservableCollection<StartChoice> WizStartChoices { get; } = [];
    public ObservableCollection<EnumChoice> WizGametypes { get; } = [];
    public ObservableCollection<string> WizMaps { get; } = [];

    private bool _loading;

    public ServersViewModel(AppServices services, MainViewModel main) : base(services)
    {
        _main = main;
        _actions = new ServerActions(services);
    }

    public override void Refresh()
    {
        Servers.Clear();
        foreach (var s in Services.State.Servers.Where(Services.IsOffered)) Servers.Add(s);
        Installations.Clear();
        foreach (var i in Services.State.Installations) Installations.Add(i);
        Selected = Services.CurrentServer ?? Servers.FirstOrDefault();
        LoadSelected();
    }

    partial void OnSelectedChanged(ServerInstance? value)
    {
        LoadSelected();
        if (value != null && _main.CurrentServer != value) _main.CurrentServer = value;
    }

    private void LoadSelected()
    {
        _loading = true;
        var s = Selected;
        if (s != null)
        {
            Name = s.Name; Mode = s.Mode; Port = s.Port; ConfigFileName = s.ConfigFileName; ConfigFolder = s.ConfigFolder;
            IsolatedHome = s.IsolatedHome; StartMap = s.StartMap ?? ""; BotListFile = s.BotListFile ?? ""; UseRcon = s.UseRcon;
            ExtraArguments = string.Join(' ', s.ExtraArguments);
            SelectedInstallation = Services.InstallationOf(s);
        }
        _loading = false;
        UpdateDerived();
    }

    private void UpdateDerived()
    {
        var s = Selected;
        var inst = SelectedInstallation;
        if (s == null || inst == null) { CommandLine = ""; ConfigPath = ""; PortStatus = ""; return; }
        CommandLine = ServerConfigBuilder.DisplayCommandLine(Path.GetFileName(inst.DedicatedExe), ServerConfigBuilder.LaunchArguments(s, inst, s.IsolatedHome ? Services.Storage.InstanceHome(s) : null));
        ConfigPath = ServerConfigBuilder.ConfigPath(s, inst, s.IsolatedHome ? Services.Storage.InstanceHome(s) : null);
        if (s.ConfigFolder == "home" && !s.IsolatedHome) ConfigPath += "  (\"home\" needs the own home folder option; using the mod folder)";
        bool running = Services.Processes.TryGetValue(s.Id, out var p) && p.State is ServerState.Running or ServerState.Starting;
        var clash = Services.State.Servers.FirstOrDefault(o => o != s && o.Port == s.Port &&
            Services.Processes.TryGetValue(o.Id, out var other) && other.State is ServerState.Running or ServerState.Starting or ServerState.Stopping);
        PortStatus = !PortChecker.IsValidPort(s.Port) ? "Pick a port from 1024 to 65535."
            : clash != null ? $"Server \"{clash.Name}\" is also set to port {s.Port}; they can't run at the same time."
            : running ? "This server is using the port now."
            : PortChecker.IsUdpPortFree(s.Port) ? $"UDP port {s.Port} is free on this computer." : $"Another program is using UDP port {s.Port}.";
    }

    partial void OnNameChanged(string value) => Apply(s => s.Name = value);
    partial void OnModeChanged(HostingMode value) => Apply(s => s.Mode = value);
    partial void OnPortChanged(decimal value) => Apply(s => s.Port = (int)value);

    [RelayCommand]
    private async Task UsePortForAll()
    {
        if (Selected is not { } s || !PortChecker.IsValidPort(s.Port)) return;
        int port = s.Port;
        if (Services.Processes.Values.Any(p => p.State is ServerState.Running or ServerState.Starting or ServerState.Stopping))
        {
            await Dialogs.MessageAsync("Shared UDP port", "Stop the running servers before changing all ports.");
            return;
        }
        if (!await Dialogs.ConfirmAsync("Shared UDP port",
            $"Use UDP {port} for all {Services.State.Servers.Count} saved servers and for new servers? Only one server can use this port at a time.",
            "Use for all")) return;
        Services.State.SetPortForAll(port);
        Services.Save();
        _main.Setup.Refresh();
        Refresh();
        Status = $"All servers now use UDP {port}.";
    }
    partial void OnConfigFileNameChanged(string value) => Apply(s => s.ConfigFileName = SafeCfgName(value));
    partial void OnConfigFolderChanged(string value) => Apply(s => s.ConfigFolder = value);
    partial void OnIsolatedHomeChanged(bool value) => Apply(s => s.IsolatedHome = value);
    partial void OnStartMapChanged(string value) => Apply(s => s.StartMap = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    partial void OnBotListFileChanged(string value) => Apply(s => s.BotListFile = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    partial void OnUseRconChanged(bool value) => Apply(s => s.UseRcon = value);
    partial void OnExtraArgumentsChanged(string value) => Apply(s => s.ExtraArguments = Configuration.CfgSyntax.Tokenize(value));
    partial void OnSelectedInstallationChanged(GameInstallation? value) => Apply(s => s.InstallationId = value?.Id ?? "");

    private static string SafeCfgName(string v)
    {
        v = v.Trim();
        if (v.Length == 0) return "";
        v = Path.GetFileName(v);
        if (!v.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase)) v += ".cfg";
        return new string(v.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.').ToArray());
    }

    private void Apply(Action<ServerInstance> a)
    {
        if (_loading || Selected == null) return;
        a(Selected);
        Services.Save();
        UpdateDerived();
        _main.UpdateNavVisibility();
    }

    [RelayCommand]
    private void OpenWizard()
    {
        if (Services.State.Installations.Count == 0)
        {
            Status = "Add a game installation first (Game Installations).";
            _main.Navigate<InstallationsViewModel>();
            return;
        }
        WizStartChoices.Clear();
        WizStartChoices.Add(new StartChoice(ServerPresets.VanillaName + " (default)",
            "The basic settings of a stock Base JKA server: Free For All on mp/ffa1, 8 players, no bots, no map rotation, no mod options.", null, null));
        if (Services.LastUsedServer is { } last)
            WizStartChoices.Add(new StartChoice($"Last used server: {last.Name}", "A copy of every setting of the server you used last, passwords included.", last, last.Id));
        foreach (var f in Services.Storage.ProfileFiles())
        {
            try
            {
                var p = AppStorage.ReadProfile(f);
                WizStartChoices.Add(new StartChoice($"Profile: {p.Name}", "A saved profile (Profiles and Presets). Passwords are not stored in profiles.", p.Server, null, p.GameAdapterId, p.ModDir));
            }
            catch (Exception) { }
        }
        WizStartFrom = WizStartChoices[0];
        WizardStep = 0;
        WizardOpen = true;
    }

    partial void OnWizStartFromChanged(StartChoice? value)
    {
        var insts = Services.State.Installations;
        var src = value?.Source;
        WizInstallation = src == null ? ServerPresets.PreferredForVanilla(insts)
            : insts.FirstOrDefault(i => i.Id == src.InstallationId)
              ?? insts.FirstOrDefault(i => i.AdapterId == value!.AdapterId && i.ModDir == value.ModDir)
              ?? insts.FirstOrDefault();
        var basis = src ?? ServerPresets.Vanilla(WizInstallation, WizInstallation is { } wi ? Services.Catalog(wi) : null);
        WizName = src == null ? "My Jedi Academy server" : basis.Name;
        WizMode = basis.Mode;
        WizHostname = basis.Cvars.GetValueOrDefault("sv_hostname") ?? "Jedi Academy server";
        WizMaxPlayers = basis.Cvars.GetValueOrDefault("sv_maxclients") ?? "8";
        WizMap = basis.MapCycle?.Entries.FirstOrDefault()?.Map ?? basis.StartMap ?? "mp/ffa1";
        WizPassword = value?.SecretsFromServerId is { } sid ? Services.Storage.Secrets.Get(sid, "g_password") ?? "" : "";
        WizRcon = value?.SecretsFromServerId is { } sid2 ? Services.Storage.Secrets.Get(sid2, "rconpassword") ?? "" : "";
        SelectGametype(basis.Cvars.GetValueOrDefault("g_gametype"));
    }

    private void SelectGametype(string? value) => WizGametype = WizGametypes.FirstOrDefault(c => c.Value == value) ?? WizGametypes.FirstOrDefault();

    partial void OnWizInstallationChanged(GameInstallation? value) => _ = LoadWizardChoicesAsync(value);

    private async Task LoadWizardChoicesAsync(GameInstallation? inst)
    {
        WizGametypes.Clear();
        WizMaps.Clear();
        if (inst == null) return;
        var cat = Services.Catalog(inst);
        if (cat.Find("g_gametype")?.Choices is { } ch) foreach (var c in ch) WizGametypes.Add(c);
        var basis = WizStartFrom?.Source;
        SelectGametype(basis?.Cvars.GetValueOrDefault("g_gametype") ?? "0");
        try
        {
            var maps = await Services.Maps(inst);
            foreach (var m in maps.Maps) WizMaps.Add(m.Name);
            if (!WizMaps.Contains(WizMap)) WizMap = WizMaps.FirstOrDefault() ?? "";
        }
        catch (Exception ex) { Status = "Couldn't list the maps: " + ex.Message; }
    }

    [RelayCommand] private void WizardNext() { if (WizardStep < 3) WizardStep++; }
    [RelayCommand] private void WizardBack() { if (WizardStep > 0) WizardStep--; }
    [RelayCommand] private void WizardCancel() => WizardOpen = false;

    [RelayCommand]
    private async Task WizardFinish()
    {
        if (WizInstallation == null) return;
        foreach (var (label, v) in new[] { ("Server name", WizHostname), ("Password", WizPassword), ("Rcon password", WizRcon) })
            if (Configuration.CfgSyntax.ValidateValue(v, label == "Server name") is string err) { await Dialogs.MessageAsync(label, err); return; }
        if (WizRcon.Contains(' ')) { await Dialogs.MessageAsync("Rcon password", "The rcon password can't contain spaces."); return; }
        var cat = Services.Catalog(WizInstallation);
        string name = WizName.Trim().Length > 0 ? WizName.Trim() : "Server";
        var start = WizStartFrom;
        var s = start?.Source is { } src ? ServerPresets.CopyOf(src, name) : ServerPresets.Vanilla(WizInstallation, cat);
        s.Name = name;
        s.InstallationId = WizInstallation.Id;
        s.Mode = WizMode;
        s.Port = Services.State.SharedServerPort;
        s.StartMap = string.IsNullOrWhiteSpace(WizMap) ? null : WizMap;
        if (s.MapCycle?.Entries.FirstOrDefault()?.Map is { } first && !string.Equals(first, s.StartMap, StringComparison.OrdinalIgnoreCase)) s.MapCycle = null;
        s.ConfigFolder = "home";
        // settings the chosen game doesn't have are dropped, not written
        foreach (var k in s.Cvars.Keys.Where(k => !cat.IsAvailable(k)).ToList()) s.Cvars.Remove(k);
        void Set(string n, string? v) { if (v != null && cat.IsAvailable(n)) s.Cvars[n] = v; }
        Set("sv_hostname", WizHostname);
        Set("sv_maxclients", int.TryParse(WizMaxPlayers, out var mp) && mp is > 0 and <= 64 ? mp.ToString() : null);
        Set("g_gametype", WizGametype?.Value);
        Services.State.Servers.Add(s);
        if (WizPassword.Length > 0) Services.Storage.Secrets.Set(s.Id, "g_password", WizPassword);
        if (WizRcon.Length > 0) Services.Storage.Secrets.Set(s.Id, "rconpassword", WizRcon);
        Services.Save();
        Services.Log($"Created server \"{s.Name}\" on port {s.Port}.");
        WizardOpen = false;
        _main.ReloadServers();
        _main.CurrentServer = s;
        Refresh();
        Status = "Created. Fine-tune it in the other sections, then Preview and save, or start it from the Dashboard.";
    }

    [RelayCommand]
    private async Task Delete()
    {
        if (Selected is not { } s) return;
        if (Services.Processes.TryGetValue(s.Id, out var p) && p.State is ServerState.Running or ServerState.Starting)
        { await Dialogs.MessageAsync("Running", "Stop the server before deleting it."); return; }
        if (!await Dialogs.ConfirmAsync("Delete server", $"Remove \"{s.Name}\" from JA_ServerForge?\n\nIts cfg file in the game folder is not deleted.", "Remove")) return;
        Services.State.Servers.Remove(s);
        Services.Storage.Secrets.RemoveServer(s.Id);
        Services.Save();
        _main.ReloadServers();
        Refresh();
    }

    [RelayCommand] private async Task PreviewSave() { if (Selected is { } s) await _actions.PreviewAndSaveAsync(s, Dialogs); }

    [RelayCommand]
    private async Task ImportExisting()
    {
        if (Selected is not { } s || SelectedInstallation is not { } inst) return;
        var path = await Dialogs.PickFileAsync("Import a server cfg", inst.ModPath ?? inst.BasePath, ("Config files", ["*.cfg"]));
        if (path == null) return;
        var doc = Configuration.CfgDocument.Load(path);
        var cat = Services.Catalog(inst);
        var r = CfgImporter.Apply(doc, s, cat.Manifest.HasCvar, (k, v) => Services.Storage.Secrets.Set(s.Id, k, v));
        Services.Save();
        LoadSelected();
        Status = $"Imported {r.Settings} settings" + (r.Rotation ? ", a map rotation" : "") + (r.BotList != null ? $" and the bot list {r.BotList}" : "") + $" from {Path.GetFileName(path)}. Nothing in the file was run.";
    }
}
