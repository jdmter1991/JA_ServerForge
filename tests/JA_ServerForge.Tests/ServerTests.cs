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

    [Theory]
    [InlineData("home")]
    [InlineData("base")]
    [InlineData("mod")]
    public async Task Repeated_launch_uses_the_selected_file_without_saving(string folder)
    {
        var (inst, _) = NicJKInstall();
        var storage = new AppStorage(Path.Combine(inst.RootPath, "data"));
        var server = new ServerInstance { ConfigFolder = folder, ConfigFileName = "chosen.cfg" };
        var home = storage.InstanceHome(server);
        var path = ServerConfigBuilder.ConfigPath(server, inst, home);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const string saved = "// manual launch settings\nset fraglimit 25\nmap mp/ffa1\n";
        File.WriteAllText(path, saved);
        var stamp = File.GetLastWriteTimeUtc(path);
        server.Cvars["fraglimit"] = "99";
        for (int i = 0; i < 3; i++)
        {
            Assert.True(await ServerConfigBuilder.EnsureLaunchConfigAsync(server, inst, home,
                () => throw new InvalidOperationException("Unexpected save")));
            Assert.Equal(new[] { "+exec", "chosen.cfg" }, ServerConfigBuilder.LaunchArguments(server, inst, home).TakeLast(2));
        }
        Assert.Equal(saved, File.ReadAllText(path));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
        Assert.Empty(Directory.GetFiles(storage.BackupsDir, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Missing_cfg_requires_one_successful_save_in_the_selected_home()
    {
        var (inst, _) = NicJKInstall();
        var server = new ServerInstance();
        var home = Path.Combine(inst.RootPath, "separate");
        File.WriteAllText(Path.Combine(inst.ModPath!, server.EffectiveConfigFileName), "map mp/ffa2");
        var path = ServerConfigBuilder.ConfigPath(server, inst, home);
        Assert.False(await ServerConfigBuilder.EnsureLaunchConfigAsync(server, inst, home, () => Task.FromResult(false)));
        Assert.False(await ServerConfigBuilder.EnsureLaunchConfigAsync(server, inst, home, () => Task.FromResult(true)));
        int saves = 0;
        Task<bool> Save()
        {
            saves++;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "map mp/ffa1");
            return Task.FromResult(true);
        }
        Assert.True(await ServerConfigBuilder.EnsureLaunchConfigAsync(server, inst, home, Save));
        Assert.True(await ServerConfigBuilder.EnsureLaunchConfigAsync(server, inst, home, Save));
        Assert.Equal(1, saves);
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
        var dir = Directory.CreateTempSubdirectory("jasf");
        string path = Path.Combine(dir.FullName, "s.dat");
        try
        {
            const string sample = "serverforge-test-password-for-roundtrip";
            var store = new SecretStore(path);
            store.Set("srv", "rconpassword", sample);
            Assert.Equal(sample, new SecretStore(path).Get("srv", "rconpassword"));
            if (OperatingSystem.IsWindows())
            {
                Assert.DoesNotContain(sample, File.ReadAllText(path).Replace("\0", ""), StringComparison.Ordinal);
            }
            else
            {
                const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                Assert.Equal(owner, File.GetUnixFileMode(path));
                File.SetUnixFileMode(path, owner | UnixFileMode.GroupRead);
                store.Set("srv", "rconpassword", "changed");
                Assert.Equal(owner, File.GetUnixFileMode(path));
                Assert.Equal("changed", new SecretStore(path).Get("srv", "rconpassword"));
            }
            store.RemoveServer("srv");
            Assert.Null(new SecretStore(path).Get("srv", "rconpassword"));
            Assert.Single(dir.GetFiles());
        }
        finally
        {
            File.Delete(path);
            dir.Delete();
        }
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
        p.Start(Shell, ["/c", "echo ------ Server Initialization ------ & echo Server: mp/ffa1 & echo \"two words\" & powershell.exe -NoProfile -NonInteractive -Command Start-Sleep -Seconds 30"], dir, Path.Combine(dir, "log.txt"));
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
        a.Start(Shell, ["/c", "echo Server: mp/ffa1 & powershell.exe -NoProfile -NonInteractive -Command Start-Sleep -Seconds 30"], dir, null);
        b.Start(Shell, ["/c", "echo Server: mp/duel1 & powershell.exe -NoProfile -NonInteractive -Command Start-Sleep -Seconds 30"], dir, null);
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

    [Fact]
    public void VanillaPresetUsesBaseGameDefaults()
    {
        var (inst, _) = NicJKInstall();
        var s = ServerPresets.Vanilla(inst, null);
        Assert.Equal("0", s.Cvars["g_gametype"]);
        Assert.Equal("8", s.Cvars["sv_maxclients"]);
        Assert.Equal("20", s.Cvars["fraglimit"]);   // NicJK's own default is 0; vanilla sets the base value back
        Assert.Equal("mp/ffa1", s.StartMap);
        Assert.Null(s.MapCycle);
        Assert.Null(s.BotListFile);
        Assert.Equal(HostingMode.Lan, s.Mode);
        var baseManifest = Metadata.PackagedManifests.Load(Metadata.PackagedManifests.OpenJK)!;
        foreach (var (k, v) in s.Cvars.Where(kv => baseManifest.Find(kv.Key) != null && kv.Key != "sv_hostname"))
            Assert.Equal(baseManifest.Find(k)!.Default, v);
        Assert.Equal("0", s.Cvars["g_manualBlock"]);   // no NicJK extras in the vanilla setup
    }

    [Fact]
    public void VanillaPresetPrefersPlainBaseInstallation()
    {
        var withMod = new GameInstallation { RootPath = "a", ModDir = "nicjk" };
        var plain = new GameInstallation { RootPath = "b" };
        Assert.Same(plain, ServerPresets.PreferredForVanilla([withMod, plain]));
    }

    [Fact]
    public void LastServerIsRemembered()
    {
        var storage = new AppStorage(Directory.CreateTempSubdirectory("jasf_state").FullName);
        var state = new AppState();
        var s = ServerPresets.Vanilla(null, null);
        state.Servers.Add(s);
        state.LastServerId = s.Id;
        storage.SaveState(state);
        Assert.Equal(s.Id, storage.LoadState().LastServerId);
    }

    [Fact]
    public void VanillaAndEslDisableNativeCombatEvenOnNicJK()
    {
        var (inst, cat) = NicJKInstall();
        var library = Metadata.RuleLibrary.Load(cat);
        var file = ServerPresetLibrary.Load();
        var defaults = file.Presets.Where(p => p.Id.StartsWith("esl_", StringComparison.Ordinal))
            .Select(p => ServerPresetLibrary.Create(p, file, inst, cat, library))
            .Prepend(ServerPresets.Vanilla(inst, cat)).ToList();
        Assert.Equal(4, defaults.Count);
        foreach (var server in defaults)
        {
            Assert.Equal("0", server.Cvars["g_rotsCombat"]);
            Assert.Equal("0", server.Cvars["g_expandedforcepowers"]);
            Assert.Equal("off", server.Rules["rots"]);
        }
    }

    [Fact]
    public void RotsAndSwtorAreChosenSeparately()
    {
        var (_, cat) = NicJKInstall();
        var lib = Metadata.RuleLibrary.Load(cat);
        var rots = lib.Category("rots")!; var swtor = lib.Category("swtor")!; var saber = lib.Category("saber")!;
        var s = new ServerInstance();
        Metadata.RuleLibrary.Apply(s, saber, saber.Find("jk2_102")!);
        Metadata.RuleLibrary.Apply(s, rots, rots.Find("on")!);
        Metadata.RuleLibrary.Apply(s, swtor, swtor.Find("source")!);
        Assert.Equal("1", s.Cvars["g_rotsCombat"]);
        Assert.Equal(("1", "1"), (s.Cvars["g_expandedforcepowers"], s.Cvars["g_expandedforcepowers_mode"]));
        Metadata.RuleLibrary.Apply(s, rots, rots.Find("off")!);
        Assert.Equal("0", s.Cvars["g_rotsCombat"]);
        Assert.Equal("1", s.Cvars["g_expandedforcepowers"]);
        Metadata.RuleLibrary.Apply(s, swtor, swtor.Find("vanilla")!);
        Assert.Equal("0", s.Cvars["g_expandedforcepowers"]);
        Assert.Same(saber.Find("jk2_102"), Metadata.RuleLibrary.Matching(s, saber));
        Assert.Same(rots.Find("off"), Metadata.RuleLibrary.Matching(s, rots, n => cat.Find(n)?.Default));
    }

    [Fact]
    public void RuleCategoriesCombineWithoutOverlap()
    {
        var (inst, cat) = NicJKInstall();
        var lib = Metadata.RuleLibrary.Load(cat);
        Assert.Equal(["gamemode", "limits", "saber", "rots", "blocking", "lightning", "force", "forcesides", "swtor", "weapons", "rules", "server"], lib.Categories.Select(c => c.Id));
        // no setting belongs to two categories
        var all = lib.Categories.SelectMany(c => c.CvarNames).ToList();
        Assert.Equal(all.Count, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(all, n => n.StartsWith("g_mb2", StringComparison.OrdinalIgnoreCase));

        var s = ServerPresets.Vanilla(inst, cat);
        var gt = lib.Category("gamemode")!;
        Assert.Contains(gt.Modules, m => m.Title == "Team FFA" && m.Set.Single().Value == "6");
        Metadata.RuleLibrary.Apply(s, gt, gt.Find("GT_DUEL")!);
        var mode = lib.Category("limits")!; var saber = lib.Category("saber")!; var force = lib.Category("force")!;
        Metadata.RuleLibrary.Apply(s, mode, mode.Find("esl_duel")!);
        Metadata.RuleLibrary.Apply(s, saber, saber.Find("jk2_102")!);
        Metadata.RuleLibrary.Apply(s, force, force.Find("esl_duel")!);
        Assert.Equal("3", s.Cvars["g_gametype"]);
        Assert.Equal("10", s.Cvars["timelimit"]);
        Assert.DoesNotContain("g_gametype", mode.CvarNames);
        Assert.Equal("1", s.Cvars["g_jk2_102sabersystem"]);
        Assert.Equal("20", s.Cvars["sv_fps"]);
        Assert.Equal("163837", s.Cvars["g_forcePowerDisable"]);
        Assert.Same(mode.Find("esl_duel"), Metadata.RuleLibrary.Matching(s, mode));
        // switching the limits leaves the game mode, saber system and force rules alone
        Metadata.RuleLibrary.Apply(s, mode, mode.Find("esl_ffa")!);
        Assert.Equal("500", s.Cvars["fraglimit"]);
        Assert.Equal("3", s.Cvars["g_gametype"]);
        Assert.Equal("1", s.Cvars["g_jk2_102sabersystem"]);
        Assert.Equal("163837", s.Cvars["g_forcePowerDisable"]);
        // a hand change shows as custom
        s.Cvars["fraglimit"] = "7";
        Assert.Null(Metadata.RuleLibrary.Matching(s, mode));
    }

    [Fact]
    public void SabersAndMeleeLeavesOnlyThoseTwoWeapons()
    {
        var (_, cat) = NicJKInstall();
        var weapons = Metadata.RuleLibrary.Load(cat).Category("weapons")!;
        long v = long.Parse(weapons.Find("sabers_melee")!.Set.Single().Value);
        var bits = cat.Manifest.Bitmasks["weapons"];
        var allowed = bits.Where(b => b.Bit < 19 && (v & (1L << b.Bit)) == 0).Select(b => b.Symbol).ToList();
        Assert.Equal(["WP_MELEE", "WP_SABER"], allowed);
    }

    [Fact]
    public void TheRotationDecidesTheStartMapAndFfa1IsTheFallback()
    {
        var (inst, cat) = NicJKInstall();
        var s = new ServerInstance { Name = "Start", StartMap = null };
        string text = ServerConfigBuilder.Plan(s, inst, cat, _ => null).Document.ToString();
        Assert.Contains("map mp/ffa1", text);   // nothing set: the fallback
        s.StartMap = "mp/duel1";
        s.MapCycle = new MapCycle { Name = "R", Prefix = "r", StartIndex = 1, Entries = [new() { Map = "mp/ffa3" }, new() { Map = "mp/ffa5" }] };
        text = ServerConfigBuilder.Plan(s, inst, cat, _ => null).Document.ToString();
        Assert.Contains("vstr r2", text);       // the rotation's own start step wins over the start map
        Assert.DoesNotContain("map mp/duel1", text);
        Assert.DoesNotContain("map mp/ffa1", text);
    }

    [Fact]
    public void NicJKOnlyChoicesAreHiddenOnOpenJK()
    {
        var openjk = new GameCatalog { Adapter = new OpenJKAdapter(), Manifest = new OpenJKAdapter().LoadManifest() };
        var lib = Metadata.RuleLibrary.Load(openjk);
        Assert.DoesNotContain(lib.Categories, c => c.Id is "saber" or "blocking" or "lightning");
        Assert.Null(lib.Category("rules")?.Find("nicjk_extended"));
        Assert.All(lib.Categories.SelectMany(c => c.Modules).SelectMany(m => m.Set), a => Assert.True(openjk.IsAvailable(a.Name)));
        Assert.Contains(lib.Categories, c => c.Id == "gamemode");
    }

    [Fact]
    public void NicJKPresetsNeedNicJK()
    {
        var file = ServerPresetLibrary.Load();
        var (nicjk, cat) = NicJKInstall();
        var basejka = new GameInstallation { RootPath = nicjk.RootPath, DetectedAdapterId = "basejka" };
        Assert.Equal(7, file.Presets.Count(p => p.RequiresNicJK));
        Assert.All(file.Presets, p => Assert.True(ServerPresetLibrary.Fits(p, nicjk)));
        Assert.All(file.Presets.Where(p => p.RequiresNicJK), p => Assert.False(ServerPresetLibrary.Fits(p, basejka)));
        var s = ServerPresetLibrary.Create(file.Presets.First(p => p.Id == "nicjk_jka_jk2_102_ffa"), file, nicjk, cat, Metadata.RuleLibrary.Load(cat));
        Assert.Equal("1", s.Cvars["g_jka_jk2_102sabersystem"]);
        Assert.Equal("1", s.Cvars["g_lightningBlockEnabled"]);
        Assert.Equal("524275", s.Cvars["g_weaponDisable"]);
        Assert.Null(s.BotListFile);   // the bot list file isn't in this test install
        Assert.NotNull(s.MapCycle);
    }

    [Theory]
    [InlineData("nicjk_rots_ffa", "1", "0", "bots_rots.cfg")]
    [InlineData("nicjk_rots_swtor_ffa", "1", "1", "bots_rots_swtor.cfg")]
    [InlineData("nicjk_basejka_expanded_swtor_ffa", "0", "1", "bots_mixed.cfg")]
    public void RotsAndSwtorPresetsSwitchTheirSystems(string id, string rots, string powers, string bots)
    {
        var file = ServerPresetLibrary.Load();
        var (inst, cat) = NicJKInstall();
        var preset = file.Presets.Single(p => p.Id == id);
        var server = ServerPresetLibrary.Create(preset, file, inst, cat, Metadata.RuleLibrary.Load(cat));
        var plan = ServerConfigBuilder.Plan(server, inst, cat, _ => null);
        Assert.Empty(plan.Errors);
        var values = plan.Document.EffectiveValues();
        foreach (var (name, value) in preset.Cvars)
        {
            Assert.True(cat.IsAvailable(name), name);   // every option of the preset is one this build has
            Assert.Equal(value, values[name]);
        }
        Assert.Equal(rots, values["g_rotsCombat"]);
        Assert.Equal(powers, values["g_expandedforcepowers"]);
        Assert.Equal("0", values["g_jk2_102sabersystem"]);
        Assert.Equal("0", values["g_jka_jk2_102sabersystem"]);
        Assert.Equal("0", values["g_manualBlock"]);
        Assert.Equal(bots, preset.Bots);
        Assert.NotNull(server.MapCycle);
    }

    [Fact]
    public void ExpandedFfaKeepsBaseSaberAndUsesTunedBlock()
    {
        var file = ServerPresetLibrary.Load();
        var (inst, cat) = NicJKInstall();
        var preset = file.Presets.Single(p => p.Id == "nicjk_basejka_expanded_ffa");
        var rules = Metadata.RuleLibrary.Load(cat);
        var server = ServerPresetLibrary.Create(preset, file, inst, cat, rules);
        var gameplay = rules.Category("rules")!;
        var extended = gameplay.Find("nicjk_extended")!;
        Assert.Equal("NicJK extended rules", extended.Title);
        Assert.Equal(extended.Id, server.Rules["rules"]);
        server.Rules["rules"] = "basejka_enforce"; // Existing installations
        Assert.Same(extended, Metadata.RuleLibrary.Matching(server, gameplay));
        var target = new ServerInstance { BotListFile = "bots_mixed.cfg" };
        target.Cvars["g_forceBothSides"] = "0";
        target.Cvars["g_permodelanims"] = "0";
        target.Cvars["g_forcePowerDisable"] = "16353";
        Metadata.RuleLibrary.Apply(target, gameplay, extended);
        foreach (var (name, value) in preset.Cvars)
            if (name is not ("g_forceBothSides" or "g_permodelanims"))
                Assert.Equal(value, target.Cvars[name]);
        Assert.Equal("0", target.Cvars["g_forceBothSides"]);
        Assert.Equal("0", target.Cvars["g_permodelanims"]);
        Assert.Equal("16353", target.Cvars["g_forcePowerDisable"]);
        Assert.Equal("bots_mixed.cfg", target.BotListFile);
        Metadata.RuleLibrary.Apply(target, gameplay, gameplay.Find("basejka_enforce")!);
        Assert.False(target.Cvars.ContainsKey("g_ledgeGrab"));
        Assert.Equal("0", target.Cvars["g_fixWeaponAttackAnim"]);
        Assert.True(server.RequiresNicJK);
        Assert.Equal(26, server.MapCycle!.Entries.Count);
        Assert.Equal("ninpib_classic", server.MapCycle.Entries[20].Map);
        Assert.DoesNotContain(server.MapCycle.Entries, x => x.Map == "vjun3");
        Assert.All(file.Presets.Where(p => p.RequiresNicJK), p => Assert.Equal(p.Id.StartsWith("nicjk_rots") ? "NicJK Prequels FFA" : "NicJK FFA", p.Rotation));
        Assert.Equal("524275", server.Cvars["g_weaponDisable"]);
        Assert.Equal("200", server.Cvars["g_forceRegenTime"]);
        foreach (var name in new[] { "g_jk2_102sabersystem", "g_jka_jk2_102sabersystem", "g_manualBlock", "g_tweakForce", "g_tweakSaber" })
            Assert.Equal("0", server.Cvars[name]);
        foreach (var name in new[] { "g_ledgeGrab", "g_debugMelee", "g_expandedMelee", "g_bossMelee",
            "g_acrobaticAttacks", "g_spAttacks", "g_forceBothSides", "g_forceCombo", "g_pushPullKnockDown",
            "g_saberAlwaysBlock", "japp_saberTweaks", "g_lightningBlockEnabled", "g_forceExp", "g_permodelanims" })
            Assert.Equal("1", server.Cvars[name]);
        foreach (var name in new[] { "g_spForces", "g_gripOpenSaber", "g_saberNoForceDrain" })
            Assert.Equal("2", server.Cvars[name]);
        Assert.Equal("0.95", server.Cvars["japp_saberBlockChanceMin"]);
        Assert.Equal("0.95", server.Cvars["japp_saberBlockChanceMax"]);
        Assert.Equal("999.0", server.Cvars["japp_saberBlockStanceParity"]);
        Assert.Equal("5", server.Cvars["g_lightningBlockCost"]);
        Assert.Equal("0.7", server.Cvars["g_lightningBlockReduction"]);
        Assert.DoesNotContain(server.Cvars.Keys, ServerInstance.IsSecret);
        var plan = ServerConfigBuilder.Plan(server, inst, cat, _ => null);
        Assert.Empty(plan.Errors);
        foreach (var (name, value) in preset.Cvars)
            Assert.Equal(value, plan.Document.EffectiveValues()[name]);
        var force = rules.Category("force")!;
        Metadata.RuleLibrary.Apply(server, force, force.Find("neutral")!);
        var values = ServerConfigBuilder.Plan(server, inst, cat, _ => null).Document.EffectiveValues();
        var mask = int.Parse(values["g_forcePowerDisable"]);
        Assert.Equal(values["g_forcePowerDisable"], values["g_forcePowerDisableFFA"]);
        Assert.Equal(new[] { 1, 2, 3, 4, 14, 15, 16, 17 },
            Enumerable.Range(0, 18).Where(i => (mask & (1 << i)) == 0).ToArray());
        Assert.Equal("1", values["g_forceBothSides"]);
        Metadata.RuleLibrary.Apply(server, force, force.Find("all")!);
        Assert.Equal("0", server.Cvars["g_forcePowerDisable"]);
        Assert.Equal("0", server.Cvars["g_forcePowerDisableFFA"]);
        cat.PresenceByName["g_ledgeGrab"] = Presence.NotInBuild;
        var older = ServerPresetLibrary.Create(preset, file, inst, cat, rules);
        Assert.False(older.Cvars.ContainsKey("g_ledgeGrab"));
    }

    [Fact]
    public void SwitchingExecutableIsolatesBuildAndCfg()
    {
        var (inst, nic) = NicJKInstall();
        inst.RuntimeCvarListPath = "old-list.txt";
        string exe = Path.Combine(inst.RootPath, "jampDed.exe");
        File.WriteAllText(exe, "original server");
        var other = InstallationDetector.ForExecutable(inst, exe, [inst]);
        Assert.NotEqual(inst.Id, other.Id);
        Assert.Equal("nicjk", inst.ModDir);
        Assert.Null(other.ModDir);
        Assert.Null(other.RuntimeCvarListPath);
        Assert.Equal("basejka", other.AdapterId);
        Assert.Same(other, InstallationDetector.ForExecutable(inst, exe, [inst, other]));
        var cat = GameCatalog.Build(other);
        Assert.DoesNotContain(cat.AvailableCvars, x => cat.IsNicJKSetting(x));
        Assert.Contains(nic.AvailableCvars, x => x.Name == "g_ledgeGrab" && nic.IsNicJKSetting(x) && x.Type == Metadata.CvarType.Bool);
        var server = new ServerInstance { ConfigFolder = "base" };
        server.Cvars["g_ledgeGrab"] = "1";
        server.Cvars["sv_maxRate"] = "25000";
        File.WriteAllText(ServerConfigBuilder.ConfigPath(server, other), "set g_forceBothSides 1; set custom_user 42\ng_expandedMelee 1\n");
        var plan = ServerConfigBuilder.Plan(server, other, cat, _ => null);
        var text = plan.Document.ToString();
        Assert.DoesNotContain("g_forceBothSides", text);
        Assert.DoesNotContain("g_expandedMelee", text);
        Assert.DoesNotContain("g_ledgeGrab", text);
        Assert.Contains("custom_user", text);
        Assert.Contains("sv_maxRate", text);
        Assert.Equal("1", server.Cvars["g_ledgeGrab"]);
        Assert.DoesNotContain("nicjk", ServerConfigBuilder.LaunchArguments(server, other, null));
    }

    [Fact]
    public void MissingNicJkBinaryDoesNotUnlockModSettings()
    {
        var (inst, _) = NicJKInstall();
        InstallationDetector.Detect(inst);
        Assert.NotEqual(NicJKAdapter.AdapterId, inst.AdapterId);
        Assert.Throws<FileNotFoundException>(() => InstallationDetector.ForExecutable(inst, inst.DedicatedExe, [inst]));
    }

    [Fact]
    public void MissingRotationMapsFallBack()
    {
        var (inst, cat) = NicJKInstall();
        var s = new ServerInstance { Name = "F", StartMap = null };
        s.Cvars["g_gametype"] = "3";
        s.MapCycle = new MapCycle { Name = "R", Prefix = "r", Entries = [new() { Map = "custom_a" }, new() { Map = "mp/duel2" }, new() { Map = "custom_b" }] };
        var maps = new HashSet<string>(["mp/duel1", "mp/duel2", "mp/ffa1"], StringComparer.OrdinalIgnoreCase);
        var plan = ServerConfigBuilder.Plan(s, inst, cat, _ => null, maps);
        Assert.Empty(plan.Errors);
        Assert.Contains("set r1 \"map mp/duel2; set nextmap vstr r1\"", plan.Document.ToString());
        s.MapCycle.Entries.RemoveAt(1);
        plan = ServerConfigBuilder.Plan(s, inst, cat, _ => null, maps);
        Assert.Empty(plan.Errors);
        Assert.Contains("map mp/duel1", plan.Document.ToString());   // none installed: the duel default
        // automatic map cycle without a rotation
        s.MapCycle = null; s.AutoMapCycle = true;
        Assert.Contains("set g_autoMapCycle \"1\"", ServerConfigBuilder.Plan(s, inst, cat, _ => null, maps).Document.ToString());
    }

    [Theory]
    [InlineData("nicjk_basejka_ffa", "0", "0", "40", "bots_mixed.cfg", "bots_tested.cfg")]
    [InlineData("nicjk_jk2_102_ffa", "0", "0", "20", "bots_mixed.cfg", "bots_tested.cfg")]
    [InlineData("nicjk_jka_jk2_102_ffa", "0", "0", "40", "bots_mixed.cfg", "bots_eu.cfg")]
    [InlineData("nicjk_basejka_expanded_ffa", "0", "0", "40", "bots_mixed.cfg", "bots_tested.cfg")]
    [InlineData("nicjk_basejka_expanded_swtor_ffa", "0", "1", "40", "bots_mixed.cfg", "bots_tested.cfg")]
    [InlineData("nicjk_rots_ffa", "1", "0", "40", "bots_rots.cfg", null)]
    [InlineData("nicjk_rots_swtor_ffa", "1", "1", "40", "bots_rots_swtor.cfg", null)]
    public void PresetUsesInstalledRosterAndNamedModes(string id, string rots, string swtor, string fps, string bots, string? fallback)
    {
        var file = ServerPresetLibrary.Load();
        var (inst, cat) = NicJKInstall();
        try
        {
            var preset = file.Presets.Single(p => p.Id == id);
            var rules = Metadata.RuleLibrary.Load(cat);
            ServerInstance Build() => ServerPresetLibrary.Create(preset, file, inst, cat, rules);
            Assert.Null(Build().BotListFile);
            if (fallback != null)
            {
                File.WriteAllText(Path.Combine(inst.BasePath, fallback), "");
                Assert.Equal(fallback, Build().BotListFile);
            }
            File.WriteAllText(Path.Combine(inst.BasePath, bots), "");
            var generated = Build();
            Assert.Equal(29071, generated.Port);
            Assert.Equal(bots, generated.BotListFile);
            var plan = ServerConfigBuilder.Plan(generated, inst, cat, _ => null);
            Assert.Empty(plan.Errors);
            var values = plan.Document.EffectiveValues();
            Assert.Equal(rots, values["g_rotsCombat"]);
            Assert.Equal(swtor, values["g_expandedforcepowers"]);
            Assert.Equal(fps, values["sv_fps"]);
            Assert.Equal("1", values["g_permodelanims"]);
            Assert.Equal("524275", values["g_weaponDisable"]);
            Assert.Contains($"exec \"{bots}\"", plan.Document.ToString());
        }
        finally { Directory.Delete(inst.RootPath, true); }
    }

    [Fact]
    public void ResetIsAPreviewUntilSavedAndKeepsServerIdentityAndPasswords()
    {
        var (inst, cat) = NicJKInstall();
        try
        {
            var file = ServerPresetLibrary.Load();
            var rules = Metadata.RuleLibrary.Load(cat);
            var current = ServerPresetLibrary.Create(file.Presets.Single(p => p.Id == "nicjk_basejka_expanded_swtor_ffa"), file, inst, cat, rules);
            current.Mode = HostingMode.Lan;
            current.Name = "Local";
            current.Port = 29778;
            current.ConfigFileName = "local.cfg";
            current.ConfigFolder = "mod";
            current.Cvars["sv_hostname"] = "Example";
            current.Cvars["g_expandedforcepowers"] = "0";
            current.Cvars["g_rotsCombat"] = "1";
            current.ExtraLines.Add("echo manual");
            string path = ServerConfigBuilder.ConfigPath(current, inst);
            const string original = "set g_password fixture\nset rconpassword old\nset g_rotsCombat 1\nset stale_value 9\nexec old.cfg\n";
            File.WriteAllText(path, original);
            var fresh = ServerPresetLibrary.DefaultsFor(current, file, inst, cat, rules);
            Assert.Equal(current.Id, fresh.Id);
            Assert.Equal(current.Name, fresh.Name);
            Assert.Equal(current.Mode, fresh.Mode);
            Assert.Equal(current.Port, fresh.Port);
            Assert.Equal(current.InstallationId, fresh.InstallationId);
            Assert.Equal("Example", fresh.Cvars["sv_hostname"]);
            Assert.Equal(path, ServerConfigBuilder.ConfigPath(fresh, inst));
            Assert.Empty(fresh.ExtraLines);
            Assert.Single(current.ExtraLines);
            Assert.Equal("0", current.Cvars["g_expandedforcepowers"]);
            var ordinary = ServerConfigBuilder.Plan(fresh, inst, cat, _ => null);
            Assert.Contains("stale_value", ordinary.Document.ToString());
            var plan = ServerConfigBuilder.Plan(fresh, inst, cat, key => key == "rconpassword" ? "updated" : null, replaceExisting: true);
            Assert.Empty(plan.Errors);
            var values = plan.Document.EffectiveValues();
            Assert.Equal("0", values["g_rotsCombat"]);
            Assert.Equal("1", values["g_expandedforcepowers"]);
            Assert.Equal("fixture", values["g_password"]);
            Assert.Equal("updated", values["rconpassword"]);
            Assert.DoesNotContain("stale_value", values.Keys);
            Assert.DoesNotContain("old.cfg", plan.Document.ToString());
            Assert.DoesNotContain(fresh.Cvars.Keys, ServerInstance.IsSecret);
            Assert.Equal(original, File.ReadAllText(path));
            current.PresetId = "removed_preset";
            Assert.Throws<InvalidOperationException>(() => ServerPresetLibrary.DefaultsFor(current, file, inst, cat, rules));
            current.PresetId = null;
            Assert.Equal("20", ServerPresetLibrary.DefaultsFor(current, file, inst, cat, rules).Cvars["fraglimit"]);
        }
        finally { Directory.Delete(inst.RootPath, true); }
    }

    [Fact]
    public void SharedPortIsUsedForEveryLaunchAndSurvivesTemplateReset()
    {
        var (inst, cat) = NicJKInstall();
        try
        {
            var file = ServerPresetLibrary.Load();
            var rules = Metadata.RuleLibrary.Load(cat);
            var state = new AppState();
            Assert.Equal(29071, state.SharedServerPort);
            state.Servers.Add(ServerPresets.Vanilla(inst, cat));
            state.Servers.AddRange(file.Presets.Select(p => ServerPresetLibrary.Create(p, file, inst, cat, rules)));
            Assert.All(state.Servers, s => Assert.Equal(29071, s.Port));
            state.SetPortForAll(29978);
            Assert.Throws<ArgumentOutOfRangeException>(() => state.SetPortForAll(0));
            Assert.Equal(29978, state.SharedServerPort);
            foreach (var s in state.Servers)
            {
                var defaults = ServerPresetLibrary.DefaultsFor(s, file, inst, cat, rules);
                var args = ServerConfigBuilder.LaunchArguments(defaults, inst, null);
                Assert.Equal("29978", args[args.IndexOf("net_port") + 1]);
            }
        }
        finally { Directory.Delete(inst.RootPath, true); }
    }

    [Fact]
    public void PresetsKnowWhichPacksOfOtherGamesTheyNeed()
    {
        string root = Directory.CreateTempSubdirectory("sf_packs").FullName;
        try
        {
            string nicjk = Path.Combine(root, "nicjk"), ja = Path.Combine(root, "base", "ja_ROTS");
            Directory.CreateDirectory(nicjk); Directory.CreateDirectory(ja);
            string[] folders = [Path.Combine(root, "base"), nicjk];
            void Pack(string path, string entry)
            {
                using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
                zip.CreateEntry(entry);
            }
            Pack(Path.Combine(nicjk, "karlach_rots.pk3"), "models/players/karlach_rots/model.glm");   // a character alone is not enough
            Assert.False(Assets.GamePacks.Has(folders, "rots"));
            Pack(Path.Combine(ja, "zz_rots_anims.pk3"), "ext_data/rots/rots.dat");
            Assert.True(Assets.GamePacks.Has(folders, "rots"));
            Assert.False(Assets.GamePacks.Has(folders, "swtor"));
            var integrated = Path.Combine(nicjk, "japro-assets.pk3");
            Pack(integrated, "models/players/rots_humanoid_test/_humanoid.gla");
            Assert.False(Assets.GamePacks.Has([nicjk], "rots"));
            Assert.False(Assets.GamePacks.Has([nicjk], "swtor"));
            File.Delete(integrated);
            Pack(integrated, "ext_data/swtorfx.cfg");
            Assert.True(Assets.GamePacks.Has(folders, "swtor"));
            File.Delete(integrated);
            Pack(Path.Combine(nicjk, "zz_swtorfx_all.pk3"), "ext_data/swtorfx.cfg");
            Assert.True(Assets.GamePacks.Has(folders, "swtor"));
        }
        finally { Directory.Delete(root, true); }
        var file = ServerPresetLibrary.Load();
        Assert.Equal(["rots", "swtor"], Assets.GamePacks.NeededBy(new ServerInstance { PresetId = "nicjk_rots_swtor_ffa" }, file));
        Assert.Empty(Assets.GamePacks.NeededBy(new ServerInstance(), file));
        Assert.All(file.Presets, p => Assert.Equal(p.Rules.GetValueOrDefault("rots") is "on" or "on_norating" || p.Bots?.Contains("rots") == true, p.Needs.Contains("rots")));
        Assert.Null(Assets.GamePacks.Hint([]));
    }
}
