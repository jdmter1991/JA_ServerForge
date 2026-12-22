using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JA_ServerForge.App.Services;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.ViewModels;

public sealed record AdapterChoice(string? Id, string Label);

public partial class InstallationsViewModel : PageViewModel
{
    private readonly MainViewModel _main;
    public override string Title => "Game Installations";
    public override string Glyph => "▣";
    public ObservableCollection<GameInstallation> Installations { get; } = [];
    public ObservableCollection<string> Executables { get; } = [];
    public ObservableCollection<string> ModFolders { get; } = [];
    public ObservableCollection<string> Evidence { get; } = [];
    public ObservableCollection<string> Problems { get; } = [];
    public ObservableCollection<string> CatalogNotes { get; } = [];
    public List<AdapterChoice> AdapterChoices { get; } =
        [new(null, "Automatic (detected)"), .. AdapterRegistry.All.Select(a => new AdapterChoice(a.Id, a.DisplayName))];

    [ObservableProperty] private GameInstallation? _selected;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string? _exe;
    [ObservableProperty] private string? _modDir;
    [ObservableProperty] private AdapterChoice? _adapter;
    [ObservableProperty] private string _detected = "";
    [ObservableProperty] private string _catalogSummary = "";
    [ObservableProperty] private bool _busy;
    private bool _loading;

    public InstallationsViewModel(AppServices services, MainViewModel main) : base(services) => _main = main;

    public override void Refresh()
    {
        Installations.Clear();
        foreach (var i in Services.State.Installations) Installations.Add(i);
        Selected ??= Services.CurrentInstallation ?? Installations.FirstOrDefault();
        Load();
    }

    partial void OnSelectedChanged(GameInstallation? value) => Load();

    private void Load()
    {
        _loading = true;
        Executables.Clear(); ModFolders.Clear(); Evidence.Clear(); Problems.Clear(); CatalogNotes.Clear();
        var i = Selected;
        if (i != null)
        {
            Name = i.Name;
            foreach (var e in InstallationDetector.FindDedicatedExecutables(i.RootPath)) Executables.Add(e);
            if (i.DedicatedExe.Length > 0 && !Executables.Contains(i.DedicatedExe)) Executables.Add(i.DedicatedExe);
            Exe = i.DedicatedExe;
            ModFolders.Add("(none: base game)");
            foreach (var m in InstallationDetector.FindModFolders(i.RootPath, i.BaseDir)) ModFolders.Add(m);
            ModDir = i.ModDir ?? "(none: base game)";
            Adapter = AdapterChoices.First(a => a.Id == i.AdapterOverride);
            foreach (var e in i.DetectionEvidence) Evidence.Add(e);
            foreach (var p in i.Validate()) Problems.Add(p);
            Detected = $"{AdapterRegistry.Get(i.DetectedAdapterId).DisplayName}, confidence {i.DetectionConfidence:P0}";
            var cat = Services.Catalog(i);
            foreach (var n in cat.Notes) CatalogNotes.Add(n);
            int avail = cat.AvailableCvars.Count();
            CatalogSummary = $"{avail} options available for this build" +
                (cat.Manifest.Cvars.Count > avail ? $" ({cat.Manifest.Cvars.Count - avail} known options are not in it)" : "") +
                $"; saber systems: {string.Join(", ", cat.AvailableSaberSystems.Select(s => s.DisplayName).DefaultIfEmpty("none"))}.";
        }
        _loading = false;
    }

    private void Changed(Action<GameInstallation> a, bool redetect = false)
    {
        if (_loading || Selected == null) return;
        a(Selected);
        if (redetect)
        {
            Selected.RuntimeCvarListPath = null;
            Selected.RuntimeCvarListUtc = null;
            InstallationDetector.Detect(Selected);
        }
        if (Selected.AdapterOverride == NicJKAdapter.AdapterId && Selected.DetectedAdapterId != NicJKAdapter.AdapterId)
        {
            Selected.AdapterOverride = null;
            Status = "Select an installed NicJK dedicated server to use NicJK settings.";
        }
        Services.InvalidateInstallation(Selected);
        Services.EnsurePresets();
        Services.Save();
        _main.ReloadServers();
        Load();
    }

    partial void OnNameChanged(string value) { if (!_loading && Selected != null) { Selected.Name = value; Services.Save(); } }
    partial void OnExeChanged(string? value) => Changed(i =>
    {
        i.DedicatedExe = value ?? "";
        i.AdapterOverride = null;
        if (i.ModDir == null || string.Equals(i.ModDir, "nicjk", StringComparison.OrdinalIgnoreCase))
            i.ModDir = InstallationDetector.FromFolder(i.RootPath, i.DedicatedExe).ModDir;
    }, redetect: true);
    partial void OnModDirChanged(string? value) => Changed(i => i.ModDir = value == null || value.StartsWith('(') ? null : value, redetect: true);
    partial void OnAdapterChanged(AdapterChoice? value) => Changed(i => i.AdapterOverride = value?.Id);

    [RelayCommand]
    private void AutoDetect()
    {
        int added = 0;
        foreach (var root in InstallationDetector.CandidateRoots())
        {
            if (Services.State.Installations.Any(i => string.Equals(Path.GetFullPath(i.RootPath), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))) continue;
            var inst = InstallationDetector.FromFolder(root);
            Services.State.Installations.Add(inst);
            added++;
        }
        Services.Save();
        Status = added > 0 ? $"Added {added} installation(s)." : "No new installations were found. Use Add folder to pick one.";
        Refresh();
    }

    [RelayCommand]
    private async Task AddFolder()
    {
        var root = await Dialogs.PickFolderAsync("Pick the game folder (the one that holds 'base')");
        if (root == null) return;
        if (!Directory.Exists(Path.Combine(root, "base")) && Directory.Exists(Path.Combine(root, "GameData", "base"))) root = Path.Combine(root, "GameData");
        if (!Directory.Exists(Path.Combine(root, "base")))
        {
            if (!await Dialogs.ConfirmAsync("No base folder", $"{root} has no 'base' folder. Add it anyway?", "Add")) return;
        }
        var inst = InstallationDetector.FromFolder(root);
        Services.State.Installations.Add(inst);
        Services.Save();
        Selected = inst;
        Refresh();
        Status = $"Added {inst.Name}. Check the executable and mod folder below.";
    }

    [RelayCommand]
    private async Task BrowseExe()
    {
        if (Selected == null) return;
        var path = await Dialogs.PickFileAsync("Pick the dedicated server executable", Selected.RootPath);
        if (path != null) { if (!Executables.Contains(path)) Executables.Add(path); Exe = path; }
    }

    [RelayCommand]
    private async Task Remove()
    {
        if (Selected is not { } i) return;
        var users = Services.State.Servers.Where(s => s.InstallationId == i.Id).Select(s => s.Name).ToList();
        string extra = users.Count > 0 ? $"\n\nThese servers use it and will need another installation: {string.Join(", ", users)}" : "";
        if (!await Dialogs.ConfirmAsync("Remove installation", $"Remove \"{i.Name}\" from the list? Nothing is deleted from disk.{extra}", "Remove")) return;
        Services.State.Installations.Remove(i);
        Services.Save();
        Selected = null;
        Refresh();
    }

    [RelayCommand]
    private async Task Discover()
    {
        if (Selected is not { } i) return;
        if (!await Dialogs.ConfirmAsync("Discover options",
            "This starts the dedicated server once to have it list its own options:\n\n" +
            "- in LAN mode (it doesn't register with any master server),\n- on a free port,\n" +
            "- with a temporary home folder, so it writes nothing into the game folder,\n- for a few seconds, loading one map, then it quits.\n\nGo ahead?", "Start")) return;
        Busy = true;
        try
        {
            string map = "mp/ffa1";
            try
            {
                var maps = await Services.Maps(i);
                if (!maps.Maps.Any(m => m.Name == map)) map = maps.Maps.FirstOrDefault()?.Name ?? map;
            }
            catch (Exception) { }
            string outFile = Path.Combine(Services.Storage.DiscoveryDir, $"{i.Id}_cvarlist.txt");
            string home = Path.Combine(Services.Storage.DiscoveryDir, "probe_home_" + Guid.NewGuid().ToString("N")[..8]);
            var progress = new Progress<string>(m => Status = m);
            var r = await RuntimeProbe.RunAsync(i, map, outFile, home, progress);
            try { Directory.Delete(home, true); } catch (IOException) { }
            Status = r.Message;
            Services.Log($"Option discovery for {i.Name}: {r.Message}");
            if (r.Success)
            {
                i.RuntimeCvarListPath = outFile;
                i.RuntimeCvarListUtc = DateTime.UtcNow;
                Services.InvalidateInstallation(i);
                Services.Save();
            }
            else await Dialogs.MessageAsync("Discovery", r.Message + $"\n\nThe server's output is saved in {outFile}.");
        }
        finally { Busy = false; Load(); _main.UpdateNavVisibility(); }
    }

    [RelayCommand]
    private async Task ImportCvarList()
    {
        if (Selected is not { } i) return;
        var path = await Dialogs.PickFileAsync("Import a cvar list (cvarlist output or qconsole.log)", null, ("Text and logs", ["*.txt", "*.log"]), ("All files", ["*"]));
        if (path == null) return;
        var r = Metadata.RuntimeCvarList.ParseFile(path);
        if (r.Cvars.Count == 0) { await Dialogs.MessageAsync("No cvar list", "The file has no cvarlist output in it."); return; }
        string dest = Path.Combine(Services.Storage.DiscoveryDir, $"{i.Id}_cvarlist.txt");
        File.Copy(path, dest, overwrite: true);
        i.RuntimeCvarListPath = dest;
        i.RuntimeCvarListUtc = DateTime.UtcNow;
        Services.InvalidateInstallation(i);
        Services.Save();
        Status = $"Imported {r.Cvars.Count} cvars.";
        Load();
    }

    [RelayCommand]
    private void ForgetCvarList()
    {
        if (Selected is not { } i) return;
        i.RuntimeCvarListPath = null;
        i.RuntimeCvarListUtc = null;
        Services.InvalidateInstallation(i);
        Services.Save();
        Load();
    }

    [RelayCommand] private void OpenFolder() { if (Selected is { } i) AppServices.OpenFolder(i.RootPath); }
}
