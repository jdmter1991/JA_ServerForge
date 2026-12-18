using System.Runtime.InteropServices;
using JA_ServerForge.Configuration;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.MapManager;
using JA_ServerForge.Profiles;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.Tests;

public class ServerTests
{
    private static (GameInstallation inst, GameCatalog cat) NicJKInstall()
    {
        string root = Directory.CreateTempSubdirectory("jasf_inst").FullName;
        Directory.CreateDirectory(Path.Combine(root, "base"));
        Directory.CreateDirectory(Path.Combine(root, "nicjk"));
        var inst = new GameInstallation { RootPath = root, ModDir = "nicjk", DedicatedExe = Path.Combine(root, "nicjkded.x86_64.exe"), DetectedAdapterId = "nicjk" };
        var cat = new GameCatalog { Adapter = new NicJKAdapter(), Manifest = new NicJKAdapter().LoadManifest() };
        return (inst, cat);
    }

    [Fact]
    public void Generated_cfg_has_settings_rotation_and_bots_and_no_launch_only_cvars()
    {
        var (inst, cat) = NicJKInstall();
        var s = new ServerInstance { Name = "Test", Mode = HostingMode.Internet, Port = 29071, BotListFile = "bots_tested.cfg" };
        s.Cvars["sv_hostname"] = "My Server";
        s.Cvars["g_gametype"] = "0";
        s.Cvars["dedicated"] = "2";
        s.Cvars["rconpassword"] = "should-not-be-used-from-here";
        s.MapCycle = new MapCycle { Prefix = "r", Entries = [new() { Map = "mp/ffa1" }, new() { Map = "mp/ffa3" }] };
        var plan = ServerConfigBuilder.Plan(s, inst, cat, n => n == "rconpassword" ? "secretpw" : null);
        Assert.Empty(plan.Errors);
        var v = plan.Document.EffectiveValues(n => cat.Manifest.HasCvar(n));
        Assert.Equal("My Server", v["sv_hostname"]);
        Assert.Equal("secretpw", v["rconpassword"]); // from the secret store, not the instance table
        Assert.False(v.ContainsKey("dedicated"));
        string text = plan.Document.ToString();
        Assert.Contains("vstr r1", text);
        Assert.Contains("exec \"bots_tested.cfg\"", text);
        Assert.True(text.IndexOf("vstr r1") < text.IndexOf("exec \"bots_tested.cfg\""), "bots must be added after the map loads");
        var args = ServerConfigBuilder.LaunchArguments(s, inst, null);
        Assert.Equal(["+set", "dedicated", "2", "+set", "net_port", "29071", "+set", "fs_game", "nicjk", "+exec", s.EffectiveConfigFileName], args);
    }

    [Fact]
    public void Saving_twice_keeps_user_lines_and_replaces_the_managed_block()
    {
        var (inst, cat) = NicJKInstall();
        var s = new ServerInstance { Name = "Keep", StartMap = "mp/ffa1" };
        s.Cvars["sv_hostname"] = "A";
        var plan = ServerConfigBuilder.Plan(s, inst, cat, _ => null);
        File.WriteAllText(plan.Path, plan.Document.ToString() + "my_own_line 1 // keep\n");
        s.Cvars["sv_hostname"] = "B";
        s.StartMap = "mp/ffa3";
        var plan2 = ServerConfigBuilder.Plan(s, inst, cat, _ => null);
        string text = plan2.Document.ToString();
        Assert.Contains("my_own_line 1 // keep", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "JA_ServerForge: map rotation"));
        Assert.Contains("map mp/ffa3", text);
        Assert.DoesNotContain("map mp/ffa1", text);
        Assert.Contains(plan2.Diff.Cvars, c => c.Name == "sv_hostname" && c.Kind == ChangeKind.Modified);
    }

    [Fact]
    public void Cvars_missing_from_the_build_are_left_out()
    {
        var (inst, cat) = NicJKInstall();
        cat.PresenceByName["g_manualBlock"] = Presence.NotInBuild;
        var s = new ServerInstance { Name = "X" };
        s.Cvars["g_manualBlock"] = "1";
        var plan = ServerConfigBuilder.Plan(s, inst, cat, _ => null);
        Assert.DoesNotContain("g_manualBlock", plan.Document.ToString());
        Assert.Contains(plan.Warnings, w => w.Contains("g_manualBlock"));
    }

    [Fact]
    public void Injection_through_a_server_name_is_an_error()
    {
        var (inst, cat) = NicJKInstall();
        var s = new ServerInstance { Name = "X" };
        s.Cvars["sv_hostname"] = "evil\"; quit; \"";
        var plan = ServerConfigBuilder.Plan(s, inst, cat, _ => null);
        Assert.NotEmpty(plan.Errors);
        Assert.DoesNotContain("quit", plan.Document.ToString());
    }

    [Fact]
    public void Profiles_never_store_secrets_in_cvars()
    {
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        var s = new ServerInstance { Name = "P" };
        s.Cvars["rconpassword"] = "pw";
        s.Cvars["g_password"] = "pw2";
        s.Cvars["sv_hostname"] = "Name";
        string path = Path.Combine(dir, "p.json");
        AppStorage.WriteProfile(path, new ServerProfile { Name = "P", Server = s });
        string json = File.ReadAllText(path);
        Assert.DoesNotContain("pw", json.Replace("password", ""));
        var back = AppStorage.ReadProfile(path);
        Assert.Equal("Name", back.Server.Cvars["sv_hostname"]);
    }

    [Fact]
    public void Secret_store_round_trips()
    {
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        var store = new SecretStore(Path.Combine(dir, "s.dat"));
        store.Set("srv", "rconpassword", "abc");
        Assert.Equal("abc", store.Get("srv", "rconpassword"));
        Assert.DoesNotContain("abc", File.ReadAllText(Path.Combine(dir, "s.dat")).Replace("\0", ""), StringComparison.Ordinal);
    }

    private static string Shell => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/sh";

    [Fact]
    public async Task Process_manager_runs_detects_and_ends()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
        string dir = Directory.CreateTempSubdirectory("jasf dir with spaces").FullName;
        using var p = new ServerProcess();
        var states = new List<ServerState>();
        p.StateChanged += states.Add;
        // prints the line the engine prints when a map has loaded, then a quoted argument with spaces, then waits
        p.Start(Shell, ["/c", "echo ------ Server Initialization ------ & echo Server: mp/ffa1 & echo \"two words\" & ping -n 30 127.0.0.1 >nul"], dir, Path.Combine(dir, "log.txt"));
        for (int i = 0; i < 50 && p.State != ServerState.Running; i++) await Task.Delay(100);
        Assert.Equal(ServerState.Running, p.State);
        Assert.Equal("mp/ffa1", p.CurrentMap);
        Assert.NotNull(p.Pid);
        Assert.Contains(p.Snapshot(), l => l.Text.Contains("two words"));
        await p.StopAsync();
        Assert.Equal(ServerState.Stopped, p.State);
        Assert.Contains("Server: mp/ffa1", File.ReadAllText(Path.Combine(dir, "log.txt")));
    }

    [Fact]
    public async Task Process_manager_reports_a_crash_and_a_failed_start()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        using var crash = new ServerProcess();
        crash.Start(Shell, ["/c", "echo Server: mp/ffa1 & exit 3"], dir, null);
        for (int i = 0; i < 50 && crash.State is ServerState.Starting or ServerState.Running; i++) await Task.Delay(100);
        Assert.Equal(ServerState.Crashed, crash.State);
        Assert.Equal(3, crash.ExitCode);

        using var early = new ServerProcess();
        early.Start(Shell, ["/c", "echo Couldn't load something & exit 1"], dir, null);
        for (int i = 0; i < 50 && early.State == ServerState.Starting; i++) await Task.Delay(100);
        Assert.Equal(ServerState.FailedToStart, early.State);

        using var missing = new ServerProcess();
        missing.Start(Path.Combine(dir, "does-not-exist.exe"), [], dir, null);
        Assert.Equal(ServerState.FailedToStart, missing.State);
    }

    [Fact]
    public async Task Two_instances_run_independently()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        using var a = new ServerProcess();
        using var b = new ServerProcess();
        a.Start(Shell, ["/c", "echo Server: mp/ffa1 & ping -n 30 127.0.0.1 >nul"], dir, null);
        b.Start(Shell, ["/c", "echo Server: mp/duel1 & ping -n 30 127.0.0.1 >nul"], dir, null);
        for (int i = 0; i < 50 && (a.State != ServerState.Running || b.State != ServerState.Running); i++) await Task.Delay(100);
        Assert.Equal("mp/ffa1", a.CurrentMap);
        Assert.Equal("mp/duel1", b.CurrentMap);
        Assert.NotEqual(a.Pid, b.Pid);
        await a.StopAsync();
        Assert.Equal(ServerState.Running, b.State);
        await b.StopAsync();
    }

    [Fact]
    public void Port_conflicts_are_detected()
    {
        using var u = new System.Net.Sockets.UdpClient(0);
        int port = ((System.Net.IPEndPoint)u.Client.LocalEndPoint!).Port;
        Assert.False(PortChecker.IsUdpPortFree(port));
    }
}
