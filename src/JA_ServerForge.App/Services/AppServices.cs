using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using JA_ServerForge.Assets;
using JA_ServerForge.BotManager;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.MapManager;
using JA_ServerForge.Metadata;
using JA_ServerForge.Profiles;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.Services;

/// <summary>Shared state for the whole window: saved data, catalogs, scans and running servers.</summary>
public sealed class AppServices
{
    public AppStorage Storage { get; }
    public AppState State { get; private set; }
    public AppSettings Settings { get; }
    public ConcurrentDictionary<string, ServerProcess> Processes { get; } = new();
    public List<string> Activity { get; } = [];
    public event Action? Changed;
    public event Action<ServerInstance, ServerState>? ServerStateChanged;
    public event Action<string>? ActivityAdded;
    public event Action? CurrentServerChanged;

    private readonly ConcurrentDictionary<string, GameCatalog> _catalogs = new();
    private readonly ConcurrentDictionary<string, Task<MapScanner.Result>> _maps = new();
    private readonly ConcurrentDictionary<string, Task<BotScanner.Result>> _bots = new();
    private readonly ConcurrentDictionary<string, InstallationEvidence> _evidence = new();

    public AppServices(string? root = null)
    {
        Storage = new AppStorage(root);
        Settings = Storage.LoadSettings();
        try { State = Storage.LoadState(); }
        catch (Exception ex)
        {
            State = new AppState();
            Log($"Couldn't read the saved data ({ex.Message}); starting empty. The old file is kept as state.json.");
        }
        // A saved NicJK detection can outlive an uninstall or binary replacement.
        foreach (var inst in State.Installations)
        {
            try
            {
                var old = inst.DetectedAdapterId;
                var detection = InstallationDetector.Detect(inst);
                _evidence[inst.Id] = detection.evidence;
                if (old != inst.DetectedAdapterId || (File.Exists(inst.DedicatedExe) && inst.RuntimeCvarListUtc < File.GetLastWriteTimeUtc(inst.DedicatedExe))
                    || (detection.evidence.GameModulePath is string dll && inst.RuntimeCvarListUtc < File.GetLastWriteTimeUtc(dll)))
                    inst.RuntimeCvarListPath = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                inst.DetectedAdapterId = BaseJKAAdapter.AdapterId;
                inst.RuntimeCvarListPath = null;
            }
            if (inst.AdapterOverride == NicJKAdapter.AdapterId && inst.DetectedAdapterId != NicJKAdapter.AdapterId)
                inst.AdapterOverride = null;
        }
        _current = LastUsedServer is { } last && IsOffered(last) ? last : State.Servers.FirstOrDefault(IsOffered);
    }

    private ServerInstance? _current;
    public ServerInstance? CurrentServer
    {
        get => _current;
        set
        {
            _current = value;
            if (value != null && State.LastServerId != value.Id) { State.LastServerId = value.Id; Save(); }
            CurrentServerChanged?.Invoke();
        }
    }

    /// <summary>The server used last; the program opens on it, and the new-server wizard offers to copy it.</summary>
    public ServerInstance? LastUsedServer => State.Servers.FirstOrDefault(s => s.Id == State.LastServerId);

    /// <summary>
    /// First start: find the game installations and create one server with plain Base JKA settings, so the
    /// program opens on a working default. Runs once; deleting that server later doesn't bring it back.
    /// </summary>
    public void EnsureFirstRun()
    {
        int before = State.Servers.Count;
        if (State.FirstRunDone) { EnsurePresets(); if (State.Servers.Count != before) Save(); return; }
        State.FirstRunDone = true;
        if (State.Installations.Count == 0)
        {
            foreach (var root in InstallationDetector.CandidateRoots())
            {
                try { State.Installations.Add(InstallationDetector.FromFolder(root)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            if (State.Installations.Count > 0) Log($"Found {State.Installations.Count} game installation(s).");
        }
        if (State.Servers.Count == 0 && ServerPresets.PreferredForVanilla(State.Installations) is { } inst)
        {
            var s = ServerPresets.Vanilla(inst, Catalog(inst));
            s.Port = State.SharedServerPort;
            State.Servers.Add(s);
            Log($"Created the default server \"{s.Name}\" with Base JKA's own settings.");
            _current = s;
            State.LastServerId = s.Id;
        }
        EnsurePresets();
        Save();
    }

    /// <summary>
    /// Turns the built-in presets into servers, once each: NicJK presets only when a NicJK installation is found
    /// (they appear by themselves once NicJK is installed), the others on the first installation that can run.
    /// Their rotations are added to the saved rotations.
    /// </summary>
    public void EnsurePresets()
    {
        ServerPresetFile file;
        try { file = ServerPresetLibrary.Load(); }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException) { Log("Couldn't read the built-in presets: " + ex.Message); return; }
        foreach (var p in file.Presets.Where(p => !State.CreatedPresets.Contains(p.Id)))
        {
            if (NewFromPreset(file, p) is not { } s) continue;
            int afterNicJK = State.Servers.FindLastIndex(existing => existing.RequiresNicJK) + 1;
            if (p.RequiresNicJK && afterNicJK > 0) State.Servers.Insert(afterNicJK, s);
            else State.Servers.Add(s);
            State.CreatedPresets.Add(p.Id);
            if (s.MapCycle != null && !State.MapCycles.Any(c => c.Name == s.MapCycle.Name))
                State.MapCycles.Add(Profiles.AppStorage.CloneServer(new ServerInstance { MapCycle = s.MapCycle }).MapCycle!);
            Log($"Added the preset \"{s.Name}\" on port {s.Port}.");
        }
    }

    public ServerInstance SelectInstallation(ServerInstance server, GameInstallation installation)
    {
        if (!State.Installations.Contains(installation)) State.Installations.Add(installation);
        if (server.RequiresNicJK && installation.AdapterId != NicJKAdapter.AdapterId)
        {
            // Keep the built-in NicJK server and its rotation intact.
            server = State.Servers.FirstOrDefault(s => !s.RequiresNicJK && s.InstallationId == installation.Id)
                ?? ServerPresets.Vanilla(installation, Catalog(installation));
            if (!State.Servers.Contains(server))
            {
                server.Name = $"Base JKA ({Path.GetFileName(installation.DedicatedExe)})";
                server.Port = State.SharedServerPort;
                State.Servers.Add(server);
            }
            Log($"Kept the NicJK preset and switched to {server.Name}.");
        }
        else server.InstallationId = installation.Id;
        EnsurePresets();
        Save();
        return server;
    }

    // Opening a fresh preset must not reset a server that was seeded by an earlier release.
    public GameInstallation? PresetInstallation(ServerPresetDef p)
    {
        var runnable = State.Installations.Where(i => !string.IsNullOrEmpty(i.DedicatedExe) && File.Exists(i.DedicatedExe)).ToList();
        return p.RequiresNicJK ? runnable.FirstOrDefault(i => i.AdapterId == NicJKAdapter.AdapterId)
                                : ServerPresets.PreferredForVanilla(runnable);
    }

    public ServerInstance? NewFromPreset(ServerPresetFile file, ServerPresetDef p)
    {
        if (PresetInstallation(p) is not { } inst) return null;
        var cat = Catalog(inst);
        var s = ServerPresetLibrary.Create(p, file, inst, cat, RuleLibrary.Load(cat, UserRulesetsPath, out _));
        s.Port = State.SharedServerPort;
        return s;
    }

    /// <summary>Whether a server is offered: NicJK presets only while their game is NicJK.</summary>
    public bool IsOffered(ServerInstance s) => !s.RequiresNicJK || InstallationOf(s)?.AdapterId == NicJKAdapter.AdapterId;

    public GameInstallation? InstallationOf(ServerInstance? s) => s == null ? null : State.Installations.FirstOrDefault(i => i.Id == s.InstallationId);
    // Older indexes predate profile IDs. Only associate a path with its exact managed cfg.
    public string? ServerIdForConfig(string path)
    {
        foreach (var s in State.Servers)
        {
            if (InstallationOf(s) is not { } inst) continue;
            var cfg = ServerConfigBuilder.ConfigPath(s, inst, s.IsolatedHome ? Storage.InstanceHome(s) : null);
            if (Path.GetFullPath(cfg).Equals(Path.GetFullPath(path),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                return s.Id;
        }
        return null;
    }

    public GameInstallation? CurrentInstallation => InstallationOf(CurrentServer);

    public void Save()
    {
        try { Storage.SaveState(State); }
        catch (IOException ex) { Log("Couldn't save: " + ex.Message); }
        Changed?.Invoke();
    }

    public void Log(string message)
    {
        string line = $"{DateTime.Now:HH:mm:ss}  {message}";
        lock (Activity)
        {
            Activity.Add(line);
            if (Activity.Count > 500) Activity.RemoveAt(0);
        }
        ActivityAdded?.Invoke(line);
    }

    public InstallationEvidence Evidence(GameInstallation inst) => _evidence.GetOrAdd(inst.Id, _ => InstallationDetector.GatherEvidence(inst));

    public GameCatalog Catalog(GameInstallation inst) => _catalogs.GetOrAdd(inst.Id, _ => GameCatalog.Build(inst, Evidence(inst)));

    public GameCatalog? CurrentCatalog => CurrentInstallation is { } i ? Catalog(i) : null;

    public void InvalidateInstallation(GameInstallation inst)
    {
        _catalogs.TryRemove(inst.Id, out _);
        _maps.TryRemove(inst.Id, out _);
        _bots.TryRemove(inst.Id, out _);
        _evidence.TryRemove(inst.Id, out _);
    }

    private static readonly ServerPresetFile BuiltIn = ServerPresetLibrary.Load();

    /// <summary>Why a server made from a built-in preset can't be used: packages from other games are missing. null = it can.</summary>
    public string? MissingPacks(ServerInstance s) =>
        InstallationOf(s) is { } inst ? GamePacks.Hint(GamePacks.Missing(inst, GamePacks.NeededBy(s, BuiltIn))) : null;

    public GameFileSystem FileSystem(GameInstallation inst) => new(inst.SearchFolders, inst.AdapterId == NicJKAdapter.AdapterId);

    public Task<MapScanner.Result> Maps(GameInstallation inst) =>
        _maps.GetOrAdd(inst.Id, _ => Task.Run(() => MapScanner.Scan(FileSystem(inst))));

    public Task<BotScanner.Result> Bots(GameInstallation inst) =>
        _bots.GetOrAdd(inst.Id, _ => Task.Run(() => BotScanner.Scan(FileSystem(inst))));

    public ServerProcess ProcessFor(ServerInstance s) => Processes.GetOrAdd(s.Id, _ =>
    {
        var process = new ServerProcess();
        process.StateChanged += state => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (state != process.State) return;
            ServerStateChanged?.Invoke(s, state);
            if (state == ServerState.FailedToStart) Log($"Could not start {s.Name}. See Tools → Server Console.");
            Changed?.Invoke();
        });
        return process;
    });

    public string? Secret(ServerInstance s, string name) => Storage.Secrets.Get(s.Id, name);

    /// <summary>Opens a text file in Notepad (Windows) or the desktop's text editor.</summary>
    public static bool OpenInEditor(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { path }, UseShellExecute = false });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) Process.Start("open", ["-t", path]);
            else Process.Start("xdg-open", [path]);
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Calls <paramref name="onSaved"/> on the UI thread each time the file is saved (until the program closes).</summary>
    public void WatchFile(string path, Action onSaved)
    {
        var full = Path.GetFullPath(path);
        if (_watchers.ContainsKey(full)) { _watchActions[full] = onSaved; return; }
        _watchActions[full] = onSaved;
        var w = new FileSystemWatcher(Path.GetDirectoryName(full)!, Path.GetFileName(full)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName };
        DateTime last = DateTime.MinValue;
        void Fire()
        {
            // editors write in several steps; act once per save
            if ((DateTime.UtcNow - last).TotalMilliseconds < 500) return;
            last = DateTime.UtcNow;
            Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (_watchActions.TryGetValue(full, out var a)) a(); }, TimeSpan.FromMilliseconds(400));
        }
        w.Changed += (_, _) => Fire();
        w.Renamed += (_, _) => Fire();
        w.Created += (_, _) => Fire();
        w.EnableRaisingEvents = true;
        _watchers[full] = w;
    }

    private readonly ConcurrentDictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Action> _watchActions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The user's own copy of the rule choices (rulesets.json), used instead of the built-in one when present.</summary>
    public string UserRulesetsPath => Path.Combine(Storage.Root, "rulesets.json");

    public static void OpenFolder(string path)
    {
        if (!Directory.Exists(path)) return;
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) Process.Start("open", [path]);
            else Process.Start("xdg-open", [path]);
        }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
