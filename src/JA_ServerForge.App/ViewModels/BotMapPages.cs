using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JA_ServerForge.App.Services;
using JA_ServerForge.BotManager;
using JA_ServerForge.Configuration;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.MapManager;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.ViewModels;

public partial class BotEntryViewModel : ViewModelBase
{
    public BotListItem Item { get; }
    private readonly Action _changed;
    public BotEntryViewModel(BotListItem item, Action changed, bool found) { Item = item; _changed = changed; Found = found; }
    public bool Found { get; }
    public string Name { get => Item.Name; set { Item.Name = value; Touch(); } }
    public string Skill { get => Item.Skill ?? ""; set { Item.Skill = value.Length == 0 ? null : value; Touch(); } }
    public string Team { get => Item.Team ?? ""; set { Item.Team = value.Length == 0 ? null : value; Touch(); } }
    public string Delay { get => Item.DelayMs ?? ""; set { Item.DelayMs = value.Length == 0 ? null : value; Touch(); } }
    public string AltName { get => Item.AltName ?? ""; set { Item.AltName = value.Length == 0 ? null : value; Touch(); } }
    public bool Enabled
    {
        get => Item.Kind == BotListItemKind.Bot;
        set { Item.Kind = value ? BotListItemKind.Bot : BotListItemKind.DisabledBot; Touch(); }
    }
    public string Problem => string.Join(" ", Item.Validate()) + (Found || !Enabled ? "" : " Not found in this installation.");
    public bool HasProblem => Problem.Trim().Length > 0;
    private void Touch()
    {
        Item.Edited = true;
        OnPropertyChanged(string.Empty);
        _changed();
    }
}

/// <summary>Bot lists: the installation's bots on the left, the list being edited on the right.</summary>
public partial class BotManagerViewModel(AppServices services) : PageViewModel(services)
{
    public override string Title => "Bot Manager";
    public override string Glyph => "☺";
    public override bool NeedsServer => true;
    public ObservableCollection<BotDefinition> Available { get; } = [];
    public ObservableCollection<BotEntryViewModel> Entries { get; } = [];
    public ObservableCollection<string> ListFiles { get; } = [];
    public string[] Teams => BotListItem.Teams;
    public string[] Skills { get; } = ["", "1", "2", "3", "4", "5"];

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _hideShadowed = true;
    [ObservableProperty] private BotDefinition? _selectedAvailable;
    [ObservableProperty] private BotEntryViewModel? _selectedEntry;
    [ObservableProperty] private string? _selectedFile;
    [ObservableProperty] private string _fileLabel = "New list (not saved)";
    [ObservableProperty] private string _preview = "";
    [ObservableProperty] private string _problems = "";
    [ObservableProperty] private bool _dirty;
    [ObservableProperty] private bool _scanning;
    [ObservableProperty] private string _defaultSkill = "5";

    private BotList _list = new();
    private List<BotDefinition> _allBots = [];
    private HashSet<string> _botNames = new(StringComparer.OrdinalIgnoreCase);
    private GameInstallation? _inst;

    public override async void Refresh()
    {
        var inst = Services.CurrentInstallation;
        if (inst == null) return;
        if (inst != _inst)
        {
            _inst = inst;
            _list = new BotList();
            SelectedFile = null;
            FileLabel = "New list (not saved)";
            Dirty = false;
        }
        ListFiles.Clear();
        foreach (var f in FindListFiles(inst)) ListFiles.Add(f);
        Scanning = true;
        try
        {
            var r = await Services.Bots(inst);
            _allBots = r.Bots;
            _botNames = r.Bots.Select(b => b.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Status = $"{r.Bots.Count(b => !b.Shadowed)} bots found" + (r.Bots.Any(b => b.Shadowed) ? $" ({r.Bots.Count(b => b.Shadowed)} duplicate names: the game uses the first)" : "") + (r.Problems.Count > 0 ? $"; {r.Problems.Count} files couldn't be read" : "") + ".";
        }
        catch (Exception ex) { Status = "Couldn't scan the bots: " + ex.Message; }
        finally { Scanning = false; }
        FilterAvailable();
        RebuildEntries();
        if (SelectedFile == null && Services.CurrentServer?.BotListFile is { } listName)
            SelectedFile = ListFiles.FirstOrDefault(x => Path.GetFileName(x).Equals(listName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>cfg files in the base and mod folders that contain addbot commands.</summary>
    public static IEnumerable<string> FindListFiles(GameInstallation inst)
    {
        foreach (var folder in inst.SearchFolders.Where(Directory.Exists))
            foreach (var f in Directory.EnumerateFiles(folder, "*.cfg").OrderBy(x => x))
            {
                bool has = false;
                try { has = new FileInfo(f).Length < 512 * 1024 && File.ReadLines(f).Any(l => l.TrimStart().TrimStart('/').TrimStart().StartsWith("addbot", StringComparison.OrdinalIgnoreCase)); }
                catch (IOException) { }
                if (has) yield return f;
            }
    }

    partial void OnSearchChanged(string value) => FilterAvailable();
    partial void OnHideShadowedChanged(bool value) => FilterAvailable();

    private void FilterAvailable()
    {
        Available.Clear();
        foreach (var b in _allBots.Where(b => !HideShadowed || !b.Shadowed).Where(b => Search.Length == 0 ||
            b.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) || (b.Model?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false) || b.Source.Contains(Search, StringComparison.OrdinalIgnoreCase)).Take(5000))
            Available.Add(b);
    }

    private void RebuildEntries()
    {
        Entries.Clear();
        foreach (var i in _list.Items.Where(i => i.IsBot))
            Entries.Add(new BotEntryViewModel(i, Changed, _botNames.Count == 0 || _botNames.Contains(i.Name)));
        UpdatePreview();
    }

    private void Changed() { Dirty = true; UpdatePreview(); }

    private void UpdatePreview()
    {
        Preview = _list.ToString();
        var p = _list.Validate(_botNames.Count > 0 ? _botNames.Contains : null);
        Problems = p.Count == 0 ? $"{_list.EnabledBots.Count()} bots, no problems." : string.Join("\n", p);
        if (Services.CurrentServer is { } s && s.Cvars.GetValueOrDefault("sv_maxclients") is string mc && int.TryParse(mc, out int max) && _list.EnabledBots.Count() >= max)
            Problems += $"\nThe list has {_list.EnabledBots.Count()} bots but the server allows {max} players: leave room for people.";
    }

    partial void OnSelectedFileChanged(string? value)
    {
        if (value == null) return;
        try
        {
            _list = BotList.Load(value);
            FileLabel = value;
            Dirty = false;
            RebuildEntries();
        }
        catch (IOException ex) { Status = "Couldn't open it: " + ex.Message; }
    }

    [RelayCommand]
    private void Add(BotDefinition? def)
    {
        def ??= SelectedAvailable;
        if (def == null) return;
        var item = new BotListItem { Kind = BotListItemKind.Bot, Name = def.Name, Skill = DefaultSkill.Length > 0 ? DefaultSkill : null, Edited = true };
        int at = SelectedEntry != null ? _list.Items.IndexOf(SelectedEntry.Item) + 1 : _list.Items.Count;
        _list.Items.Insert(at, item);
        RebuildEntries();
        SelectedEntry = Entries.FirstOrDefault(e => e.Item == item);
        Changed();
    }

    [RelayCommand]
    private void Remove(BotEntryViewModel? e)
    {
        e ??= SelectedEntry;
        if (e == null) return;
        _list.Items.Remove(e.Item);
        RebuildEntries();
        Changed();
    }

    [RelayCommand]
    private void Duplicate(BotEntryViewModel? e)
    {
        e ??= SelectedEntry;
        if (e == null) return;
        var c = e.Item.Clone();
        c.OriginalText = null; c.Edited = true;
        _list.Items.Insert(_list.Items.IndexOf(e.Item) + 1, c);
        RebuildEntries();
        Changed();
    }

    [RelayCommand] private void MoveUp(BotEntryViewModel? e) => Move(e ?? SelectedEntry, -1);
    [RelayCommand] private void MoveDown(BotEntryViewModel? e) => Move(e ?? SelectedEntry, +1);

    /// <summary>Moves a bot past the neighbouring bot, keeping comment lines where they are.</summary>
    public void Move(BotEntryViewModel? e, int dir)
    {
        if (e == null) return;
        int idx = Entries.IndexOf(e);
        int target = idx + dir;
        if (target < 0 || target >= Entries.Count) return;
        MoveTo(e, target);
    }

    public void MoveTo(BotEntryViewModel e, int targetIndex)
    {
        int from = Entries.IndexOf(e);
        if (from < 0 || targetIndex == from || targetIndex < 0 || targetIndex >= Entries.Count) return;
        var other = Entries[targetIndex].Item;
        _list.Items.Remove(e.Item);
        int pos = _list.Items.IndexOf(other);
        _list.Items.Insert(targetIndex > from ? pos + 1 : pos, e.Item);
        RebuildEntries();
        SelectedEntry = Entries.FirstOrDefault(x => x.Item == e.Item);
        Changed();
    }

    [RelayCommand]
    private void NewList()
    {
        _list = new BotList();
        _list.Items.Add(new BotListItem { Kind = BotListItemKind.Other, OriginalText = $"// Bot list made with JA_ServerForge on {DateTime.Now:yyyy-MM-dd}" });
        SelectedFile = null;
        FileLabel = "New list (not saved)";
        Dirty = false;
        RebuildEntries();
    }

    [RelayCommand]
    private async Task Save()
    {
        if (_list == null) return;
        if (SelectedFile == null) { await SaveAs(); return; }
        await WriteAsync(SelectedFile, overwriteAsked: false);
    }

    [RelayCommand]
    private async Task SaveAs()
    {
        var inst = Services.CurrentInstallation;
        if (inst == null) return;
        var path = await Dialogs.SaveFileAsync("Save the bot list", "bots_custom.cfg", inst.ModPath ?? inst.BasePath, ("Config files", ["*.cfg"]));
        if (path == null) return;
        await WriteAsync(path, overwriteAsked: true);
    }

    private async Task WriteAsync(string path, bool overwriteAsked)
    {
        var problems = _list.Validate().Where(p => !p.Contains("no bot with this name")).ToList();
        if (problems.Count > 0) { await Dialogs.MessageAsync("Fix these first", string.Join("\n", problems)); return; }
        if (File.Exists(path) && !overwriteAsked && !await Dialogs.ConfirmAsync("Replace the file?", $"{path}\n\nThe current version is backed up first and can be restored from Settings and Diagnostics.", "Replace")) return;
        var inst = Services.CurrentInstallation;
        bool inSearchPath = inst != null && inst.SearchFolders.Any(f => string.Equals(Path.GetFullPath(Path.GetDirectoryName(path)!), Path.GetFullPath(f), StringComparison.OrdinalIgnoreCase));
        try
        {
            Services.Storage.Backups.SafeWrite(path, _list.ToString(), "Saving bot list", keepByPath: true);
            _list.FilePath = path;
            foreach (var i in _list.Items) { if (i.IsBot && i.Edited) { i.OriginalText = i.ToLine(); i.Edited = false; } }
            SelectedFile = null;
            if (!ListFiles.Contains(path)) ListFiles.Add(path);
            SelectedFile = path;
            Dirty = false;
            Status = $"Saved {path}." + (inSearchPath ? "" : " It isn't in the game's base or mod folder, so the server can't exec it from there.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await Dialogs.MessageAsync("Couldn't save", ex.Message); }
    }

    [RelayCommand]
    private async Task Import()
    {
        var path = await Dialogs.PickFileAsync("Open a bot list", Services.CurrentInstallation?.BasePath, ("Config files", ["*.cfg"]), ("All files", ["*"]));
        if (path == null) return;
        _list = BotList.Load(path);
        SelectedFile = null;
        FileLabel = path + " (imported; Save as to keep it in the game folder)";
        _list.FilePath = null;
        Dirty = true;
        RebuildEntries();
    }

    [RelayCommand]
    private async Task UseForServer()
    {
        if (Services.CurrentServer is not { } s) return;
        if (SelectedFile == null || Dirty) { await Dialogs.MessageAsync("Save first", "Save the list into the game's base or mod folder first."); return; }
        s.BotListFile = Path.GetFileName(SelectedFile);
        Services.Save();
        Status = $"\"{s.Name}\" now runs exec {s.BotListFile} after loading its map.";
    }
}

public partial class CycleEntryViewModel(MapCycleEntry entry, Action changed, bool installed, string? longName) : ViewModelBase
{
    public MapCycleEntry Entry { get; } = entry;
    public string Map => Entry.Map;
    public string Label => longName != null ? $"{Entry.Map}  ({longName})" : Entry.Map;
    public bool Installed { get; } = installed;
    public string GameType
    {
        get => Entry.GameType ?? "";
        set { Entry.GameType = value.Length == 0 ? null : value; OnPropertyChanged(); changed(); }
    }
}

/// <summary>Map library and the selected server's rotation; named rotations can be kept as presets.</summary>
public partial class MapCyclesViewModel(AppServices services) : PageViewModel(services)
{
    public override string Title => "Map Cycles";
    public override string Glyph => "⟳";
    public override bool NeedsServer => true;
    public ObservableCollection<MapInfo> Library { get; } = [];
    public ObservableCollection<CycleEntryViewModel> Entries { get; } = [];
    public ObservableCollection<MapCycle> Presets { get; } = [];
    public ObservableCollection<string> GameTypeValues { get; } = [];
    public CycleEnd[] Ends { get; } = [CycleEnd.Loop, CycleEnd.StayOnLast];

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _typeFilter = "";
    /// <summary>Single-player maps sit in the same folders; multiplayer maps are the ones an .arena file lists.</summary>
    [ObservableProperty] private bool _onlyMultiplayer = true;
    [ObservableProperty] private MapInfo? _selectedMap;
    [ObservableProperty] private CycleEntryViewModel? _selectedEntry;
    [ObservableProperty] private MapCycle? _selectedPreset;
    [ObservableProperty] private string _preview = "";
    [ObservableProperty] private string _problems = "";
    [ObservableProperty] private CycleEnd _end;
    [ObservableProperty] private int _startIndex;
    [ObservableProperty] private string _prefix = "sf_rot";
    [ObservableProperty] private string _gameTypeHelp = "";
    private List<MapInfo> _maps = [];
    private bool _loading;

    private static string DefaultPrefix(ServerInstance s)
    {
        string core = ServerInstance.SafeFilePart(s.Name).Replace("_", "");
        return "sf_" + core[..Math.Min(8, core.Length)] + "_";
    }

    /// <summary>The selected server's rotation, created on first use.</summary>
    private MapCycle Cycle
    {
        get
        {
            var s = Services.CurrentServer!;
            return s.MapCycle ??= new MapCycle { Name = s.Name + " rotation", Prefix = DefaultPrefix(s) };
        }
    }

    public override async void Refresh()
    {
        if (Services.CurrentInstallation is not { } inst || Services.CurrentServer == null) return;
        Presets.Clear();
        foreach (var p in Services.State.MapCycles) Presets.Add(p);
        var gt = Services.Catalog(inst).Find("g_gametype");
        GameTypeValues.Clear();
        GameTypeValues.Add("");
        if (gt?.Choices != null) foreach (var c in gt.Choices) GameTypeValues.Add(c.Value);
        GameTypeHelp = gt?.Choices != null ? "Game type before each map (blank keeps the current one): " + string.Join(", ", gt.Choices.Select(c => $"{c.Value} {c.Label}")) : "Game type before each map (blank keeps the current one).";
        try
        {
            var r = await Services.Maps(inst);
            _maps = r.Maps;
            Status = $"{r.Maps.Count} maps installed" + (r.Problems.Count > 0 ? $"; {r.Problems.Count} files couldn't be read" : "") + ".";
        }
        catch (Exception ex) { Status = "Couldn't scan the maps: " + ex.Message; }
        FilterLibrary();
        LoadCycle();
    }

    private void LoadCycle()
    {
        if (Services.CurrentServer == null) return;
        _loading = true;
        var c = Services.CurrentServer.MapCycle;
        End = c?.End ?? CycleEnd.Loop;
        StartIndex = c?.StartIndex ?? 0;
        Prefix = c?.Prefix ?? DefaultPrefix(Services.CurrentServer);
        _loading = false;
        Entries.Clear();
        var byName = _maps.ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);
        if (c != null)
            foreach (var e in c.Entries)
                Entries.Add(new CycleEntryViewModel(e, Changed, byName.ContainsKey(e.Map), byName.GetValueOrDefault(e.Map)?.LongName));
        UpdatePreview();
    }

    partial void OnSearchChanged(string value) => FilterLibrary();
    partial void OnTypeFilterChanged(string value) => FilterLibrary();
    partial void OnOnlyMultiplayerChanged(bool value) => FilterLibrary();
    partial void OnEndChanged(CycleEnd value) { if (!_loading && Services.CurrentServer != null) { Cycle.End = value; Changed(); } }
    partial void OnStartIndexChanged(int value) { if (!_loading && Services.CurrentServer != null) { Cycle.StartIndex = Math.Max(0, value); Changed(); } }
    partial void OnPrefixChanged(string value) { if (!_loading && Services.CurrentServer != null) { Cycle.Prefix = value; Changed(); } }

    private void FilterLibrary()
    {
        Library.Clear();
        foreach (var m in _maps.Where(m => Search.Length == 0 || m.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) || (m.LongName?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false))
                               .Where(m => !OnlyMultiplayer || m.Types.Count > 0)
                               .Where(m => TypeFilter.Length == 0 || m.Types.Contains(TypeFilter, StringComparer.OrdinalIgnoreCase)))
            Library.Add(m);
    }

    private void Changed()
    {
        Services.Save();
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var c = Services.CurrentServer?.MapCycle;
        if (c == null || c.Entries.Count == 0) { Preview = "No rotation: the server starts on its start map (Server Instances) and stays there."; Problems = ""; return; }
        Preview = string.Join("\n", c.ToCfgLines());
        var p = c.Validate(_maps.Count > 0 ? _maps.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) : null);
        if (Services.CurrentCatalog?.IsAvailable("g_autoMapCycle") == true && Services.CurrentServer!.Cvars.GetValueOrDefault("g_autoMapCycle") is "1")
            p.Add("g_autoMapCycle is on: the game may pick the next map from its arena files instead of this rotation.");
        Problems = p.Count == 0 ? "No problems." : string.Join("\n", p);
    }

    [RelayCommand]
    private void Add(MapInfo? m)
    {
        m ??= SelectedMap;
        if (m == null || Services.CurrentServer == null) return;
        var e = new MapCycleEntry { Map = m.Name };
        int at = SelectedEntry != null ? Cycle.Entries.IndexOf(SelectedEntry.Entry) + 1 : Cycle.Entries.Count;
        Cycle.Entries.Insert(at, e);
        LoadCycle();
        SelectedEntry = Entries.FirstOrDefault(x => x.Entry == e);
        Changed();
    }

    [RelayCommand]
    private void Remove(CycleEntryViewModel? e)
    {
        e ??= SelectedEntry;
        if (e == null || Services.CurrentServer?.MapCycle == null) return;
        Cycle.Entries.Remove(e.Entry);
        LoadCycle();
        Changed();
    }

    [RelayCommand]
    private void DuplicateEntry(CycleEntryViewModel? e)
    {
        e ??= SelectedEntry;
        if (e == null) return;
        var copy = new MapCycleEntry { Map = e.Entry.Map, GameType = e.Entry.GameType };
        Cycle.Entries.Insert(Cycle.Entries.IndexOf(e.Entry) + 1, copy);
        LoadCycle();
        Changed();
    }

    [RelayCommand] private void MoveUp(CycleEntryViewModel? e) => MoveBy(e ?? SelectedEntry, -1);
    [RelayCommand] private void MoveDown(CycleEntryViewModel? e) => MoveBy(e ?? SelectedEntry, 1);
    private void MoveBy(CycleEntryViewModel? e, int d) { if (e != null) MoveTo(e, Entries.IndexOf(e) + d); }

    public void MoveTo(CycleEntryViewModel e, int target)
    {
        var list = Cycle.Entries;
        int from = list.IndexOf(e.Entry);
        if (from < 0 || target < 0 || target >= list.Count || target == from) return;
        list.RemoveAt(from);
        list.Insert(target, e.Entry);
        LoadCycle();
        SelectedEntry = Entries.FirstOrDefault(x => x.Entry == e.Entry);
        Changed();
    }

    [RelayCommand] private void SetStart(CycleEntryViewModel? e) { e ??= SelectedEntry; if (e != null) StartIndex = Entries.IndexOf(e); }

    [RelayCommand]
    private void Clear()
    {
        if (Services.CurrentServer == null) return;
        Services.CurrentServer.MapCycle = null;
        Changed();
        LoadCycle();
    }

    [RelayCommand]
    private async Task SavePreset()
    {
        if (Services.CurrentServer?.MapCycle is not { } c) return;
        var name = await Dialogs.PromptAsync("Save rotation", "Name for this rotation:", c.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        var copy = System.Text.Json.JsonSerializer.Deserialize<MapCycle>(System.Text.Json.JsonSerializer.Serialize(c))!;
        copy.Name = name.Trim();
        Services.State.MapCycles.RemoveAll(x => x.Name == copy.Name);
        Services.State.MapCycles.Add(copy);
        Services.Save();
        Refresh();
    }

    [RelayCommand]
    private void LoadPreset()
    {
        if (SelectedPreset == null || Services.CurrentServer == null) return;
        Services.CurrentServer.MapCycle = System.Text.Json.JsonSerializer.Deserialize<MapCycle>(System.Text.Json.JsonSerializer.Serialize(SelectedPreset));
        Changed();
        LoadCycle();
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedPreset == null) return;
        Services.State.MapCycles.Remove(SelectedPreset);
        Services.Save();
        Refresh();
    }

    [RelayCommand]
    private async Task ImportFromCfg()
    {
        var path = await Dialogs.PickFileAsync("Import a rotation from a cfg", Services.CurrentInstallation?.BasePath, ("Config files", ["*.cfg"]));
        if (path == null || Services.CurrentServer == null) return;
        var c = MapCycle.Import(CfgDocument.Load(path));
        if (c == null) { await Dialogs.MessageAsync("No rotation", "The file has no \"map X; set nextmap vstr Y\" rotation."); return; }
        c.Name = Path.GetFileNameWithoutExtension(path) + " rotation";
        Services.CurrentServer.MapCycle = c;
        Changed();
        LoadCycle();
        Status = $"Imported {c.Entries.Count} maps. Nothing in the file was run.";
    }

    [RelayCommand]
    private async Task ExportCfg()
    {
        if (Services.CurrentServer?.MapCycle is not { } c) return;
        var path = await Dialogs.SaveFileAsync("Export the rotation", "rotation.cfg", Services.CurrentInstallation?.ModPath, ("Config files", ["*.cfg"]));
        if (path == null) return;
        Services.Storage.Backups.SafeWrite(path, string.Join(Environment.NewLine, c.ToCfgLines()) + Environment.NewLine, "Exporting rotation", keepByPath: true);
        Status = $"Exported to {path}.";
    }
}
