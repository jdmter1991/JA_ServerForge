using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using JA_ServerForge.App.Services;
using JA_ServerForge.App.ViewModels;
using JA_ServerForge.App.Views;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.ServerManager;

// Renders every page of JA_ServerForge off screen into PNG files, using a private data folder.
//   Screenshots <output folder> <game folder> [mod folder] [exe name]
// It reads the game folder only; it starts no server and writes nothing there.

string outDir = Path.GetFullPath(args[0]);
string game = args[1];
string? mod = args.Length > 2 ? args[2] : null;
string? exe = args.Length > 3 ? Path.Combine(game, args[3]) : null;
Directory.CreateDirectory(outDir);
string home = Path.Combine(outDir, "data");
Environment.SetEnvironmentVariable("JA_SERVERFORGE_HOME", home);

AppBuilder.Configure<JA_ServerForge.App.App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();

var services = new AppServices(home);
if (services.State.Installations.Count == 0)
{
    var inst = InstallationDetector.FromFolder(game, exe, mod);
    services.State.Installations.Add(inst);
    var s = new ServerInstance { Name = "Screenshot server", InstallationId = inst.Id, Mode = HostingMode.Lan, Port = 29099, StartMap = "mp/ffa1", BotListFile = "bots_tested.cfg" };
    s.Cvars["sv_hostname"] = "JA_ServerForge test";
    s.Cvars["sv_maxclients"] = "32";
    s.Cvars["g_gametype"] = "0";
    s.Cvars["g_weaponDisable"] = "524279";
    services.State.Servers.Add(s);
    services.Save();
}
services.CurrentServer = services.State.Servers[0];

var vm = new MainViewModel(services);
var window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
vm.SetDialogs(new Dialogs(window));
window.Show();
string theme = Environment.GetEnvironmentVariable("JASF_THEME") ?? "Dark";
Application.Current!.RequestedThemeVariant = theme == "Light" ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;

int i = 0;
foreach (var nav in vm.Nav.ToList())
{
    vm.Navigate(nav.Page.GetType());
    // let async page loads (map and bot scans) finish
    var until = DateTime.UtcNow + TimeSpan.FromSeconds(nav.Page is BotManagerViewModel or MapCyclesViewModel ? 25 : 3);
    while (DateTime.UtcNow < until) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(50); }
    if (nav.Page is SaberViewModel sv && sv.Systems.Count > 0) sv.Detail = sv.Systems.Last();
    Dispatcher.UIThread.RunJobs();
    var frame = window.CaptureRenderedFrame();
    string name = $"{++i:00}_{string.Concat(nav.Title.Where(char.IsLetterOrDigit))}.png";
    frame?.Save(Path.Combine(outDir, name));
    Console.WriteLine($"{name}  status: {nav.Page.Status}  visible: {nav.IsVisible}");
}
Console.WriteLine("activity:");
foreach (var a in services.Activity) Console.WriteLine("  " + a);
