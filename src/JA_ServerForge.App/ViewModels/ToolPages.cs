using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JA_ServerForge.App.Services;
using JA_ServerForge.Configuration;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;
using JA_ServerForge.Profiles;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.ViewModels;

/// <summary>Every setting the build has, searchable, plus raw cfg tools for anything the other pages don't cover.</summary>
public partial class AdvancedViewModel : CvarPageViewModel
{
    public AdvancedViewModel(AppServices services) : base(services)
    {
        Categories.Add("All");
        foreach (var c in Categorizer.Order) Categories.Add(c);
    }

    public override string Title => "Advanced Cvars";
    public override string Glyph => "≡";
    public ObservableCollection<string> Categories { get; } = [];
    public ObservableCollection<CommandInfo> Commands { get; } = [];
    [ObservableProperty] private string _category = "All";
    [ObservableProperty] private bool _includeDebug;
    [ObservableProperty] private bool _includeClient;
    [ObservableProperty] private bool _onlyUnverified;
    [ObservableProperty] private string _rawText = "";
    [ObservableProperty] private string _rawStatus = "";
    [ObservableProperty] private string _commandFilter = "";

    partial void OnCategoryChanged(string value) => Refresh();
    partial void OnIncludeDebugChanged(bool value) => Refresh();
    partial void OnIncludeClientChanged(bool value) => Refresh();
    partial void OnOnlyUnverifiedChanged(bool value) => Refresh();
    partial void OnCommandFilterChanged(string value) => FillCommands();

    protected override IEnumerable<(string group, IEnumerable<CvarInfo> cvars)> Select(GameCatalog cat)
    {
        var all = cat.Manifest.Cvars.Where(c => IncludeDebug || c.Category != Categorizer.Debug)
            .Where(c => IncludeClient || Category == Categorizer.Client || c.Category != Categorizer.Client)
            .Where(c => !OnlyUnverified || c.Confidence is Confidence.Unverified or Confidence.Imported or Confidence.Runtime && !c.Tags.Contains("nicjk"))
            .Where(c => Category == "All" || c.Category == Category);
        // keep the list manageable: at most 600 editors at once (use the filter box to narrow)
        return all.GroupBy(c => c.Category).OrderBy(g => Array.IndexOf(Categorizer.Order, g.Key))
            .Select(g => (g.Key, (IEnumerable<CvarInfo>)g.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Take(600)));
    }

    protected override void AfterRefresh(GameCatalog cat, ServerInstance s)
    {
        FillCommands();
        if (RawText.Length == 0) _ = LoadRawAsync();
    }

    private void FillCommands()
    {
        Commands.Clear();
        if (Catalog is not { } cat) return;
        foreach (var c in cat.Manifest.Commands.Where(c => CommandFilter.Length == 0 || c.Name.Contains(CommandFilter, StringComparison.OrdinalIgnoreCase)).Take(400)) Commands.Add(c);
    }

    [RelayCommand]
    private async Task AddCustom()
    {
        if (Server is not { } s) return;
        var name = await Dialogs.PromptAsync("Add a setting", "Cvar name (it is written as entered; use this for options JA_ServerForge doesn't list):");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (!CfgSyntax.IsValidName(name)) { await Dialogs.MessageAsync("Name", "Use letters, digits, _ . and - only."); return; }
        var value = await Dialogs.PromptAsync("Add a setting", $"Value for {name}:") ?? "";
        if (CfgSyntax.ValidateValue(value) is string err) { await Dialogs.MessageAsync("Value", err); return; }
        s.Cvars[name] = value;
        if (Catalog is { } cat && !cat.Manifest.HasCvar(name))
        {
            cat.Manifest.Cvars.Add(new CvarInfo { Name = name, Category = Categorizer.Categorize(name), Confidence = Confidence.UserDefined, Notes = "Added by you." });
            cat.Manifest.InvalidateIndex();
        }
        Services.Save();
        Refresh();
    }

    private async Task LoadRawAsync()
    {
        if (Server is not { } s) return;
        var plan = await new ServerActions(Services).PlanAsync(s);
        if (plan == null) return;
        RawText = string.Join("\n", plan.Document.ToString().Split('\n').Select(l => l.TrimEnd('\r')).Select(l => ServerInstance.SecretNames.Any(n => CfgSyntax.Tokenize(l).Skip(l.TrimStart().StartsWith("set") ? 1 : 0).FirstOrDefault()?.Equals(n, StringComparison.OrdinalIgnoreCase) == true) ? "// (password line hidden: edit it in General Server Settings)" : l));
        RawStatus = $"What Save would write to {plan.Path}. Edit the text and use Apply to take its settings into this server.";
    }

    [RelayCommand] private Task ReloadRaw() => LoadRawAsync();

    /// <summary>Reads settings from the edited text into the server. Parsing only: nothing in the text is run.</summary>
    [RelayCommand]
    private void ApplyRaw()
    {
        if (Server is not { } s || Catalog is not { } cat) return;
        var doc = CfgDocument.Parse(RawText);
        int n = 0;
        foreach (var (name, value) in doc.EffectiveValues(cat.Manifest.HasCvar))
        {
            if (ServerInstance.IsSecret(name) || name is "dedicated" or "net_port") continue;
            if (s.Cvars.GetValueOrDefault(name) != value) { s.Cvars[name] = value; n++; }
        }
        var managed = doc.Lines.SkipWhile(l => l.Text.Trim() != ServerConfigBuilder.ManagedStart).Skip(1).TakeWhile(l => l.Text.Trim() != ServerConfigBuilder.ManagedEnd).Select(l => l.Text).ToList();
        Services.Save();
        RawStatus = $"Applied {n} changed settings. Commands other than settings (exec, addbot, ...) aren't run; use Extra lines in Server Instances for those.";
        Refresh();
    }

    [RelayCommand]
    private async Task ImportCfg()
    {
        if (Server is not { } s || Catalog is not { } cat) return;
        var path = await Dialogs.PickFileAsync("Import settings from a cfg", Services.CurrentInstallation?.ModPath ?? Services.CurrentInstallation?.BasePath, ("Config files", ["*.cfg"]), ("All files", ["*"]));
        if (path == null) return;
        var doc = CfgDocument.Load(path);
        var risky = doc.Commands(cat.Manifest.HasCvar).Select(c => c.Verb.ToLowerInvariant()).Where(v => v is "quit" or "exec" or "rcon" or "kick" or "banaddr" or "killserver" or "writeconfig" or "cvar_restart").Distinct().ToList();
        if (risky.Count > 0 && !await Dialogs.ConfirmAsync("Commands in the file", $"The file also contains these commands: {string.Join(", ", risky)}.\n\nImporting only reads its settings; none of its commands are run. Continue?", "Import settings")) return;
        int n = 0, unknown = 0;
        foreach (var (name, value) in doc.EffectiveValues(cat.Manifest.HasCvar))
        {
            if (name is "dedicated" or "net_port") continue;
            if (ServerInstance.IsSecret(name)) { if (value.Length > 0) Services.Storage.Secrets.Set(s.Id, name, value); continue; }
            s.Cvars[name] = value; n++;
            if (!cat.Manifest.HasCvar(name))
            {
                unknown++;
                cat.Manifest.Cvars.Add(new CvarInfo { Name = name, Category = Categorizer.Categorize(name), Confidence = Confidence.Imported, Default = null, Notes = $"Found in {Path.GetFileName(path)}." });
                cat.Manifest.InvalidateIndex();
            }
        }
        Services.Save();
        Status = $"Imported {n} settings from {Path.GetFileName(path)} ({unknown} unknown to this build's metadata, kept as written). Nothing was run.";
        Refresh();
    }

    [RelayCommand]
    private async Task ExportCfg()
    {
        if (Server is not { } s) return;
        var plan = await new ServerActions(Services).PlanAsync(s);
        if (plan == null) return;
        var path = await Dialogs.SaveFileAsync("Export the server cfg", s.EffectiveConfigFileName, null, ("Config files", ["*.cfg"]));
        if (path == null) return;
        if (Services.Storage.Secrets.AllFor(s.Id).Count > 0 && !await Dialogs.ConfirmAsync("Passwords", "The exported file contains this server's passwords in plain text. Export anyway?", "Export")) return;
        Services.Storage.Backups.SafeWrite(path, plan.Document.ToString(), "Exporting server cfg", Services.ServerIdForConfig(path));
        Status = $"Exported to {path}.";
    }

    [RelayCommand]
    private async Task Compare()
    {
        if (Server is not { } s || Catalog is not { } cat) return;
        var path = await Dialogs.PickFileAsync("Compare with a cfg", Services.CurrentInstallation?.BasePath, ("Config files", ["*.cfg"]));
        if (path == null) return;
        var plan = await new ServerActions(Services).PlanAsync(s);
        if (plan == null) return;
        var d = ConfigDiff.Compare(CfgDocument.Load(path), plan.Document, cat.Manifest.HasCvar);
        var sb = new StringBuilder($"{Path.GetFileName(path)} compared with this server:\n\n");
        foreach (var c in d.Changed)
        {
            string v(string? x) => x == null ? "-" : ServerInstance.IsSecret(c.Name) ? "****" : $"\"{x}\"";
            sb.AppendLine(c.Kind switch
            {
                ChangeKind.Added => $"only here      {c.Name} = {v(c.NewValue)}",
                ChangeKind.Removed => $"only in file   {c.Name} = {v(c.OldValue)}",
                _ => $"different      {c.Name}: file {v(c.OldValue)}, here {v(c.NewValue)}",
            });
        }
        foreach (var a in d.AddedCommands) sb.AppendLine($"command here   {a}");
        foreach (var r in d.RemovedCommands) sb.AppendLine($"command in file {r}");
        await Dialogs.MessageAsync("Comparison", sb.ToString());
    }
}

/// <summary>Local console with an optional RCON fallback.</summary>
public partial class ConsoleViewModel : PageViewModel
{
    public override string Title => "Server Console";
    public override string Glyph => "❯";
    public override bool NeedsServer => true;
    public ObservableCollection<ConsoleLine> Lines { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _command = "";
    [ObservableProperty] private string _header = "";
    [ObservableProperty] private bool _followTail = true;
    [ObservableProperty] private bool _errorsOnly;
    private ServerProcess? _attached;
    private readonly DispatcherTimer _timer;

    private readonly ServerInstance? _pinned;
    private ServerInstance? Target => _pinned ?? Services.CurrentServer;

    public void Detach()
    {
        _timer.Stop();
        if (_attached != null) _attached.LineReceived -= OnLine;
        _attached = null;
    }

    public ConsoleViewModel(AppServices services, ServerInstance? pinned = null) : base(services)
    {
        _pinned = pinned;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => UpdateHeader());
        _timer.Start();
    }

    public event Action? Appended;

    public override void Refresh()
    {
        if (_attached != null) _attached.LineReceived -= OnLine;
        _attached = Target is { } s ? Services.ProcessFor(s) : null;
        Reload();
        if (_attached != null) _attached.LineReceived += OnLine;
        UpdateHeader();
    }

    private void OnLine(ConsoleLine l) => Dispatcher.UIThread.Post(() =>
    {
        if (!Matches(l)) return;
        Lines.Add(l);
        if (Lines.Count > 5000) Lines.RemoveAt(0);
        if (FollowTail) Appended?.Invoke();
    });

    private bool Matches(ConsoleLine l) => (!ErrorsOnly || l.IsError) && (Search.Length == 0 || l.Text.Contains(Search, StringComparison.OrdinalIgnoreCase));

    partial void OnSearchChanged(string value) => Reload();
    partial void OnErrorsOnlyChanged(bool value) => Reload();

    private void Reload()
    {
        Lines.Clear();
        if (_attached == null) return;
        foreach (var l in _attached.Snapshot().Where(Matches).TakeLast(5000)) Lines.Add(l);
        Appended?.Invoke();
    }

    private void UpdateHeader()
    {
        if (Target is not { } s || _attached == null) { Header = ""; return; }
        Header = $"{s.Name}: {_attached.State}" + (_attached.Pid is int pid ? $", PID {pid}" : "") + (_attached.CurrentMap is { } m ? $", map {m}" : "") +
                 (_attached.Uptime > TimeSpan.Zero ? $", up {(int)_attached.Uptime.TotalHours:00}:{_attached.Uptime.Minutes:00}:{_attached.Uptime.Seconds:00}" : "") +
                 (_attached.LogFile != null ? $"  ·  log: {_attached.LogFile}" : "");
    }

    [RelayCommand] private void Clear() => Lines.Clear();

    [RelayCommand]
    private async Task Send()
    {
        if (Target is not { } s || _attached == null || string.IsNullOrWhiteSpace(Command)) return;
        string cmd = Command.Trim();
        Command = "";
        if (_attached.Pid == null) { OnLine(new ConsoleLine(DateTime.Now, "Start the server before sending a command.", true)); return; }
        if (_attached.TrySendLocal(cmd)) return;
        string? pw = Services.Secret(s, "rconpassword");
        if (s.UseRcon && !string.IsNullOrEmpty(pw))
        {
            try
            {
                var reply = await new RconClient("127.0.0.1", s.Port).SendAsync(pw, cmd);
                OnLine(new ConsoleLine(DateTime.Now, "rcon> " + cmd, false));
                foreach (var l in (reply ?? "(no reply)").Split('\n').Where(l => l.Length > 0)) OnLine(new ConsoleLine(DateTime.Now, l, false));
            }
            catch (Exception ex) { OnLine(new ConsoleLine(DateTime.Now, "rcon failed: " + ex.Message, true)); }
        }
        else OnLine(new ConsoleLine(DateTime.Now, "Local input unavailable. Check that the server is running. Use a single command of up to 254 ASCII characters on Windows.", true));
    }

    [RelayCommand]
    private async Task SaveLog()
    {
        if (_attached == null) return;
        var path = await Dialogs.SaveFileAsync("Save the console", "console.log", null, ("Logs", ["*.log", "*.txt"]));
        if (path == null) return;
        await File.WriteAllLinesAsync(path, _attached.Snapshot().Select(l => $"[{l.Time:yyyy-MM-dd HH:mm:ss}] {l.Text}"));
        Status = $"Saved {path}.";
    }
}

public sealed record BuiltInChoice(ServerPresetDef Preset)
{
    public string Name => Preset.Name;
}

/// <summary>Saved server profiles: whole server set-ups as portable JSON files.</summary>
public partial class ProfilesViewModel(AppServices services, MainViewModel main) : PageViewModel(services)
{
    public override string Title => "Profiles and Presets";
    public override string Glyph => "❏";
    public ObservableCollection<ProfileItem> Profiles { get; } = [];
    [ObservableProperty] private ProfileItem? _selected;
    private readonly ServerPresetFile _presets = ServerPresetLibrary.Load();
    public ObservableCollection<BuiltInChoice> Defaults { get; } = [];
    [ObservableProperty] private BuiltInChoice? _selectedDefault;

    public override void Refresh()
    {
        var current = SelectedDefault?.Preset.Id ?? Services.CurrentServer?.PresetId;
        Defaults.Clear();
        foreach (var p in _presets.Presets)
            if (Services.PresetInstallation(p) != null) Defaults.Add(new BuiltInChoice(p));
        SelectedDefault = Defaults.FirstOrDefault(p => p.Preset.Id == current) ?? Defaults.FirstOrDefault();
        Profiles.Clear();
        foreach (var f in Services.Storage.ProfileFiles())
        {
            try { Profiles.Add(new ProfileItem(f, AppStorage.ReadProfile(f))); }
            catch (Exception ex) { Status = $"Skipped {Path.GetFileName(f)}: {ex.Message}"; }
        }
    }

    [RelayCommand]
    private void CreateFromDefault()
    {
        if (SelectedDefault is not { } choice || Services.NewFromPreset(_presets, choice.Preset) is not { } s)
        {
            Status = "Add a compatible dedicated server in Game Installations first.";
            return;
        }
        var label = s.Name;
        for (int i = 2; Services.State.Servers.Any(old => string.Equals(old.Name, s.Name, StringComparison.OrdinalIgnoreCase)); i++)
            s.Name = $"{label} ({i})";
        Services.State.Servers.Add(s);
        Services.Save();
        main.ReloadServers();
        main.CurrentServer = s;
        Status = $"Created {s.Name} on port {s.Port} with {s.BotListFile ?? "no bot list"}.";
    }

    private string PathFor(string name) => Path.Combine(Services.Storage.ProfilesDir, ServerInstance.SafeFilePart(name) + ".json");

    [RelayCommand]
    private async Task SaveCurrent()
    {
        if (Services.CurrentServer is not { } s) { Status = "Select a server first."; return; }
        var name = await Dialogs.PromptAsync("Save profile", "Profile name:", s.ProfileName ?? s.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        string path = PathFor(name);
        if (File.Exists(path) && !await Dialogs.ConfirmAsync("Replace?", $"A profile named \"{name}\" exists. Replace it?", "Replace")) return;
        var inst = Services.InstallationOf(s);
        var copy = AppStorage.CloneServer(s);
        AppStorage.WriteProfile(path, new ServerProfile { Name = name.Trim(), Server = copy, GameAdapterId = inst?.AdapterId, ModDir = inst?.ModDir });
        s.ProfileName = name.Trim();
        Services.Save();
        Refresh();
        Status = $"Saved profile \"{name}\" (passwords are not stored in profiles).";
    }

    [RelayCommand]
    private void CreateServer()
    {
        if (Selected is not { } p) return;
        var s = AppStorage.CloneServer(p.Profile.Server);
        s.Id = Guid.NewGuid().ToString("N");
        s.Name = p.Profile.Name;
        s.ProfileName = p.Profile.Name;
        s.ConfigFileName = "";
        s.Port = Services.State.SharedServerPort;
        var inst = Services.State.Installations.FirstOrDefault(i => i.AdapterId == p.Profile.GameAdapterId && i.ModDir == p.Profile.ModDir)
                   ?? Services.State.Installations.FirstOrDefault(i => i.AdapterId == p.Profile.GameAdapterId)
                   ?? Services.State.Installations.FirstOrDefault();
        s.InstallationId = inst?.Id ?? "";
        Services.State.Servers.Add(s);
        if (p.Profile.Secrets != null) foreach (var (k, v) in p.Profile.Secrets) Services.Storage.Secrets.Set(s.Id, k, v);
        Services.Save();
        main.ReloadServers();
        main.CurrentServer = s;
        Status = $"Created server \"{s.Name}\" on port {s.Port}" + (inst == null ? ". Pick a game installation for it in Server Instances." : $" using {inst.Name}.");
    }

    [RelayCommand]
    private async Task Rename()
    {
        if (Selected is not { } p) return;
        var name = await Dialogs.PromptAsync("Rename profile", "New name:", p.Profile.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        p.Profile.Name = name.Trim();
        string newPath = PathFor(name);
        AppStorage.WriteProfile(newPath, p.Profile);
        if (!string.Equals(newPath, p.Path, StringComparison.OrdinalIgnoreCase)) File.Delete(p.Path);
        Refresh();
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (Selected is not { } p) return;
        p.Profile.Name += " (copy)";
        AppStorage.WriteProfile(PathFor(p.Profile.Name), p.Profile);
        Refresh();
    }

    [RelayCommand]
    private async Task Delete()
    {
        if (Selected is not { } p) return;
        if (!await Dialogs.ConfirmAsync("Delete profile", $"Delete the profile \"{p.Profile.Name}\"? Servers created from it are not affected.", "Delete")) return;
        Services.Storage.Backups.Backup(p.Path, "Deleting profile");
        File.Delete(p.Path);
        Refresh();
    }

    [RelayCommand]
    private async Task Export()
    {
        if (Selected is not { } p) return;
        var path = await Dialogs.SaveFileAsync("Export profile", Path.GetFileName(p.Path), null, ("Profiles", ["*.json"]));
        if (path == null) return;
        var copy = AppStorage.ReadProfile(p.Path);
        var server = Services.State.Servers.FirstOrDefault(s => s.ProfileName == p.Profile.Name);
        if (server != null && Services.Storage.Secrets.AllFor(server.Id).Count > 0 &&
            await Dialogs.ShowAsync("Passwords", $"Include the passwords of server \"{server.Name}\" in the exported file? Anyone with the file can read them.", ["Leave them out", "Include them"]) == "Include them")
            copy.Secrets = Services.Storage.Secrets.AllFor(server.Id);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(copy, AppStorage.Json));
        Status = $"Exported to {path}" + (copy.Secrets != null ? " (with passwords)." : " (without passwords).");
    }

    [RelayCommand]
    private async Task ImportCfg()
    {
        var inst = Services.CurrentInstallation ?? Services.State.Installations.FirstOrDefault();
        var path = await Dialogs.PickFileAsync("Make a profile from a server cfg", inst?.ModPath ?? inst?.BasePath, ("Config files", ["*.cfg"]));
        if (path == null) return;
        var name = await Dialogs.PromptAsync("Profile name", "Name for the new profile:", Path.GetFileNameWithoutExtension(path));
        if (string.IsNullOrWhiteSpace(name)) return;
        string dest = PathFor(name);
        if (File.Exists(dest) && !await Dialogs.ConfirmAsync("Replace?", $"A profile named \"{name}\" exists. Replace it?", "Replace")) return;
        var r = ImportCfgAsProfile(Services, path, name.Trim(), dest, inst);
        Refresh();
        Selected = Profiles.FirstOrDefault(p => p.Path == dest);
        Status = $"Made the profile \"{name.Trim()}\" from {Path.GetFileName(path)}: {r.Settings} settings" + (r.Rotation ? ", a map rotation" : "") + (r.BotList != null ? $", bot list {r.BotList}" : "") +
                 (r.SecretsFound > 0 ? ". Passwords in the file were left out; set them on the server." : ".") + " Nothing in the file was run.";
    }

    /// <summary>Makes a profile from a cfg file. Passwords in the file are not kept.</summary>
    public static CfgImporter.Result ImportCfgAsProfile(AppServices services, string cfgPath, string name, string dest, GameAdapters.GameInstallation? inst)
    {
        var s = new ServerInstance { Name = name, ProfileName = name, InstallationId = inst?.Id ?? "", ConfigFolder = "home", StartMap = null };
        Func<string, bool> known = inst != null ? services.Catalog(inst).Manifest.HasCvar : _ => false;
        var r = CfgImporter.Apply(Configuration.CfgDocument.Load(cfgPath), s, known, null);
        AppStorage.WriteProfile(dest, new ServerProfile { Name = name, Server = s, GameAdapterId = inst?.AdapterId, ModDir = inst?.ModDir });
        return r;
    }

    [RelayCommand]
    private async Task Import()
    {
        var path = await Dialogs.PickFileAsync("Import a profile", null, ("Profiles", ["*.json"]));
        if (path == null) return;
        try
        {
            var p = System.Text.Json.JsonSerializer.Deserialize<ServerProfile>(File.ReadAllText(path), AppStorage.Json) ?? throw new InvalidDataException("Empty profile.");
            if (p.SchemaVersion > ServerProfile.CurrentSchema) throw new InvalidDataException("The profile was written by a newer JA_ServerForge.");
            string dest = PathFor(p.Name.Length > 0 ? p.Name : Path.GetFileNameWithoutExtension(path));
            AppStorage.WriteProfile(dest, p);
            Status = p.Secrets != null ? "Imported. This profile carries passwords (its author chose to include them); they are applied when you create a server from it." : "Imported.";
            Refresh();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException or IOException) { await Dialogs.MessageAsync("Couldn't import", ex.Message); }
    }
}

public sealed record ProfileItem(string Path, ServerProfile Profile)
{
    public string Name => Profile.Name;
    public string Details => $"{Profile.GameAdapterId ?? "any game"}{(Profile.ModDir != null ? " / " + Profile.ModDir : "")}, {Profile.Server.Mode}, port {Profile.Server.Port}, {Profile.Server.Cvars.Count} settings" +
        (Profile.Server.MapCycle is { Entries.Count: > 0 } c ? $", {c.Entries.Count}-map rotation" : "") + (Profile.Server.BotListFile is { } b ? $", bots: {b}" : "") + $"  ·  saved {Profile.SavedUtc:yyyy-MM-dd}";
}

/// <summary>Program settings, backups, data folder and diagnostics.</summary>
public partial class SettingsViewModel(AppServices services) : PageViewModel(services)
{
    public override string Title => "Settings and Diagnostics";
    public override string Glyph => "✚";
    public ObservableCollection<BackupEntry> Backups { get; } = [];
    [ObservableProperty] private BackupEntry? _selectedBackup;
    [ObservableProperty] private string _info = "";
    [ObservableProperty] private bool _darkTheme;

    public override void Refresh()
    {
        Backups.Clear();
        foreach (var b in Services.Storage.Backups.List().OrderByDescending(b => b.CreatedUtc)) Backups.Add(b);
        DarkTheme = Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var asm = typeof(SettingsViewModel).Assembly.GetName();
        var nic = PackagedManifests.Load(PackagedManifests.NicJK);
        var ojk = PackagedManifests.Load(PackagedManifests.OpenJK);
        Info = string.Join("\n", new[]
        {
            $"JA_ServerForge {asm.Version}",
            $".NET {Environment.Version} on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}",
            $"Data folder: {Services.Storage.Root}",
            $"NicJK metadata: {nic?.BuildId ?? "missing"} ({nic?.Cvars.Count} cvars, generated {nic?.GeneratedUtc:yyyy-MM-dd})",
            $"OpenJK metadata: {ojk?.BuildId ?? "missing"} ({ojk?.Cvars.Count} cvars)",
            $"Installations: {Services.State.Installations.Count}, servers: {Services.State.Servers.Count}, running: {Services.Processes.Values.Count(p => p.State is ServerState.Running or ServerState.Starting)}",
        });
    }

    partial void OnDarkThemeChanged(bool value)
    {
        var app = Avalonia.Application.Current;
        if (app == null) return;
        app.RequestedThemeVariant = value ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        Services.Settings.Theme = value ? "Dark" : "Light";
        Services.Storage.SaveSettings(Services.Settings);
    }

    [RelayCommand]
    private async Task Restore()
    {
        if (SelectedBackup is not { } b) return;
        if (!await Dialogs.ConfirmAsync("Restore backup", $"Put this backup back in place?\n\n{b.OriginalPath}\nfrom {b.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}\n\nThe current file is backed up first.", "Restore")) return;
        try { Services.Storage.Backups.Restore(b, Services.ServerIdForConfig(b.OriginalPath)); Status = "Restored."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status = "Couldn't restore: " + ex.Message; }
        Refresh();
    }

    [RelayCommand] private void OpenDataFolder() => AppServices.OpenFolder(Services.Storage.Root);
    [RelayCommand] private void OpenBackup() { if (SelectedBackup is { } b) AppServices.OpenFolder(Path.GetDirectoryName(b.BackupPath)!); }
    [RelayCommand] private void OpenLogs() => AppServices.OpenFolder(Services.Storage.LogsDir);
}
