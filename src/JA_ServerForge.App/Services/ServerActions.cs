using System.Text;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using JA_ServerForge.Configuration;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.Services;

/// <summary>Preview, save, start, stop and restart a server, shared by the pages that offer those buttons.</summary>
public sealed class ServerActions(AppServices services)
{
    public async Task<HashSet<string>?> MapNamesAsync(GameInstallation inst)
    {
        try { return (await services.Maps(inst)).Maps.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); }
        catch (Exception) { return null; }
    }

    public async Task<ConfigPlan?> PlanAsync(ServerInstance s, bool replaceExisting = false)
    {
        var inst = services.InstallationOf(s);
        if (inst == null) return null;
        var cat = services.Catalog(inst);
        var maps = await MapNamesAsync(inst);
        return ServerConfigBuilder.Plan(s, inst, cat, n => services.Secret(s, n), maps, s.IsolatedHome ? services.Storage.InstanceHome(s) : null, replaceExisting);
    }

    /// <summary>Shows the preview; when the user confirms, backs up the old file and writes the new one.</summary>
    public async Task<bool> PreviewAndSaveAsync(ServerInstance s, Dialogs dialogs, bool confirmOnly = false, bool replaceExisting = false)
    {
        var inst = services.InstallationOf(s);
        if (inst == null) { await dialogs.MessageAsync("No game", "Pick a game installation for this server first."); return false; }
        var plan = await PlanAsync(s, replaceExisting);
        if (plan == null) return false;
        bool ok = await ShowPreviewAsync(plan, dialogs, s);
        if (!ok) return false;
        if (plan.Errors.Count > 0) return false;
        try
        {
            var backup = services.Storage.Backups.SafeWrite(plan.Path, plan.Document.ToString(), $"Saving server \"{s.Name}\"", s.Id);
            services.Log($"Saved {plan.Path}" + (backup != null ? $" (the old version is backed up as {backup.Id})." : "."));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await dialogs.MessageAsync("Couldn't save", $"{plan.Path}\n\n{ex.Message}");
            return false;
        }
    }

    public static string DescribePlan(ConfigPlan plan)
    {
        var sb = new StringBuilder();
        foreach (var e in plan.Errors) sb.AppendLine("ERROR  " + e);
        foreach (var w in plan.Warnings) sb.AppendLine("note   " + w);
        return sb.ToString();
    }

    private static async Task<bool> ShowPreviewAsync(ConfigPlan plan, Dialogs dialogs, ServerInstance s)
    {
        var changes = new StackPanel { Spacing = 2 };
        void Row(string tag, string text, IBrush brush) => changes.Children.Add(new SelectableTextBlock { Text = $"{tag,-10} {text}", Foreground = brush, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"), FontSize = 12 });
        foreach (var e in plan.Errors) Row("ERROR", e, Brushes.OrangeRed);
        foreach (var w in plan.Warnings) Row("note", w, Brushes.Goldenrod);
        foreach (var c in plan.Diff.Changed)
        {
            string val(string? v) => v == null ? "" : ServerInstance.IsSecret(c.Name) ? "********" : $"\"{v}\"";
            string restart = c.RequiresRestart ? "  (applies at the next map change or start)" : "";
            string unknown = c.Known ? "" : "  (unknown to this build's metadata, kept as written)";
            switch (c.Kind)
            {
                case ChangeKind.Added: Row("added", $"{c.Name} = {val(c.NewValue)}{restart}{unknown}", Brushes.MediumSeaGreen); break;
                case ChangeKind.Modified: Row("changed", $"{c.Name}: {val(c.OldValue)} -> {val(c.NewValue)}{restart}{unknown}", Brushes.DeepSkyBlue); break;
                case ChangeKind.Removed: Row("removed", $"{c.Name} (was {val(c.OldValue)})", Brushes.IndianRed); break;
            }
        }
        foreach (var a in plan.Diff.AddedCommands) Row("+ command", Mask(a), Brushes.MediumSeaGreen);
        foreach (var r in plan.Diff.RemovedCommands) Row("- command", Mask(r), Brushes.IndianRed);
        int kept = plan.Diff.Cvars.Count(c => c.Kind == ChangeKind.Unchanged);
        if (changes.Children.Count == 0) Row("", "No changes.", Brushes.Gray);
        Row("", $"{kept} settings unchanged. Unknown lines and comments in the file are kept.", Brushes.Gray);

        string fullText = string.Join("\n", plan.Document.ToString().Split('\n').Select(Mask));
        var text = new TextBox { Text = fullText, IsReadOnly = true, AcceptsReturn = true, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"), FontSize = 12, TextWrapping = TextWrapping.NoWrap };
        bool result = false;
        var save = new Button { Content = plan.Errors.Count > 0 ? "Fix the errors first" : "Save", IsEnabled = plan.Errors.Count == 0, IsDefault = true, MinWidth = 120 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90 };
        var win = new Window
        {
            Title = $"Preview: {Path.GetFileName(plan.Path)}", Width = 980, Height = 720, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new DockPanel
            {
                Margin = new Avalonia.Thickness(16),
                Children =
                {
                    new TextBlock { Text = $"{plan.Path}" + (plan.Existing == null ? "  (new file)" : "  (the current file is backed up before it is replaced)"), TextWrapping = TextWrapping.Wrap, Margin = new Avalonia.Thickness(0,0,0,8), [DockPanel.DockProperty] = Dock.Top },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Avalonia.Thickness(0,8,0,0), [DockPanel.DockProperty] = Dock.Bottom, Children = { save, cancel } },
                    new TabControl
                    {
                        Items =
                        {
                            new TabItem { Header = "Changes", Content = new ScrollViewer { Content = changes } },
                            new TabItem { Header = "Whole file", Content = text },
                        },
                    },
                },
            },
        };
        save.Click += (_, _) => { result = true; win.Close(); };
        cancel.Click += (_, _) => win.Close();
        await win.ShowDialog(dialogs.Owner);
        return result;

        string Mask(string line)
        {
            foreach (var secretName in ServerInstance.SecretNames)
            {
                var toks = CfgSyntax.Tokenize(line);
                if (toks.Count >= 2 && (toks[0].Equals(secretName, StringComparison.OrdinalIgnoreCase) || toks.Count >= 3 && toks[1].Equals(secretName, StringComparison.OrdinalIgnoreCase)))
                {
                    int q = line.IndexOf('"');
                    return q >= 0 ? line[..q] + "\"********\"" : line;
                }
            }
            return line;
        }
    }

    public async Task<bool> StartAsync(ServerInstance s, Dialogs dialogs)
    {
        var inst = services.InstallationOf(s);
        if (inst == null) { await dialogs.MessageAsync("No game", "Pick a game installation for this server first."); return false; }
        var problems = inst.Validate();
        if (problems.Count > 0) { await dialogs.MessageAsync("The installation has problems", string.Join("\n", problems)); return false; }
        if (services.MissingPacks(s) is { } missing) { await dialogs.MessageAsync("Packs are missing", missing); return false; }
        if (services.State.LastServerId != s.Id) { services.State.LastServerId = s.Id; services.Save(); }
        var proc = services.ProcessFor(s);
        if (proc.State is ServerState.Running or ServerState.Starting) return true;
        if (proc.State == ServerState.Stopping) return false;
        if (!PortChecker.IsValidPort(s.Port)) { await dialogs.MessageAsync("Port", $"Port {s.Port} isn't usable. Pick one from 1024 to 65535."); return false; }
        var clash = services.State.Servers.FirstOrDefault(o => o != s && o.Port == s.Port && services.Processes.TryGetValue(o.Id, out var p) && p.State is ServerState.Running or ServerState.Starting);
        if (clash != null) { await dialogs.MessageAsync("Port in use", $"Server \"{clash.Name}\" already uses port {s.Port}."); return false; }
        if (!PortChecker.IsUdpPortFree(s.Port)) { await dialogs.MessageAsync("Port in use", $"Another program is using UDP port {s.Port}. Stop it or pick another port."); return false; }

        string? home = s.IsolatedHome ? services.Storage.InstanceHome(s) : null;
        if (!await ServerConfigBuilder.EnsureLaunchConfigAsync(s, inst, home,
                () => PreviewAndSaveAsync(s, dialogs))) return false;
        // A second instance can have claimed the shared port while the preview was open.
        if (!PortChecker.IsUdpPortFree(s.Port))
        {
            await dialogs.MessageAsync("Port in use", $"UDP {s.Port} became busy during the preview. Stop the other server and try again.");
            return false;
        }
        if (home != null) Directory.CreateDirectory(home);
        var args = ServerConfigBuilder.LaunchArguments(s, inst, home);
        proc.Redactions.Clear();
        foreach (var name in ServerInstance.SecretNames) if (services.Secret(s, name) is { Length: > 0 } v) proc.Redactions.Add(v);
        proc.Start(inst.DedicatedExe, args, Path.GetDirectoryName(inst.DedicatedExe)!, services.Storage.InstanceLog(s),
            home != null ? ServerConfigBuilder.ConsoleLogPath(inst, home) : null, s.Port, interactive: true);
        if (home == null) services.Log($"\"{s.Name}\" has no own home folder, so on Windows its console text can't be shown here; its state comes from status queries.");
        services.Log($"Starting \"{s.Name}\": {ServerConfigBuilder.DisplayCommandLine(Path.GetFileName(inst.DedicatedExe), args)}");
        if (s.Mode == HostingMode.Internet)
            services.Log($"\"{s.Name}\" announces itself to the master servers. Players outside your network can only join if UDP port {s.Port} is forwarded to this computer and allowed by the firewall.");
        return proc.State != ServerState.FailedToStart;
    }

    public async Task StopAsync(ServerInstance s)
    {
        if (!services.Processes.TryGetValue(s.Id, out var proc)) return;
        string? pw = services.Secret(s, "rconpassword");
        Func<Task<bool>>? quit = null;
        if (s.UseRcon && !string.IsNullOrEmpty(pw))
            quit = async () => { await new RconClient("127.0.0.1", s.Port).SendAsync(pw, "quit", TimeSpan.FromSeconds(1)); return true; };
        await proc.StopAsync(quit);
        services.Log($"Stopped \"{s.Name}\".");
    }

    public async Task RestartAsync(ServerInstance s, Dialogs dialogs)
    {
        await StopAsync(s);
        await StartAsync(s, dialogs);
    }
}
