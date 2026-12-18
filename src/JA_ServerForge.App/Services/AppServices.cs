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
        CurrentServer = State.Servers.FirstOrDefault();
    }

    private ServerInstance? _current;
    public ServerInstance? CurrentServer
    {
        get => _current;
        set { _current = value; CurrentServerChanged?.Invoke(); }
    }

    public GameInstallation? InstallationOf(ServerInstance? s) => s == null ? null : State.Installations.FirstOrDefault(i => i.Id == s.InstallationId);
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

    public GameFileSystem FileSystem(GameInstallation inst) => new(inst.SearchFolders);

    public Task<MapScanner.Result> Maps(GameInstallation inst) =>
        _maps.GetOrAdd(inst.Id, _ => Task.Run(() => MapScanner.Scan(FileSystem(inst))));

    public Task<BotScanner.Result> Bots(GameInstallation inst) =>
        _bots.GetOrAdd(inst.Id, _ => Task.Run(() => BotScanner.Scan(FileSystem(inst))));

    public ServerProcess ProcessFor(ServerInstance s) => Processes.GetOrAdd(s.Id, _ => new ServerProcess());

    public string? Secret(ServerInstance s, string name) => Storage.Secrets.Get(s.Id, name);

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
