using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.Tests;

public class RuntimeTests
{
    [Fact]
    public void Cmdlist_output_is_parsed()
    {
        var lines = new[]
        {
            "S    A    sv_hostname = \"x\"",
            "1 total cvars",
            " clientkick^2 - Kick a user from the server by userid^7",
            " cvarlist^2 - Show all cvars^7",
            " map",
            "3 total commands",
        };
        var r = RuntimeCvarList.Parse(lines, "t");
        Assert.Equal(["clientkick", "cvarlist", "map"], r.Commands.Select(c => c.Name).ToArray());
        Assert.Equal("Kick a user from the server by userid", r.Commands[0].Description);
        Assert.Null(r.Commands[2].Description);
    }

    [Fact]
    public void Status_response_is_parsed()
    {
        string packet = "\xff\xff\xff\xffstatusResponse\n\\sv_hostname\\My ^1Server\\mapname\\mp/ffa3\\g_gametype\\0\n5 0 \"Kyle\"\n3 48 \"^2Player\"\n";
        var st = ServerQuery.Parse(packet)!;
        Assert.Equal("mp/ffa3", st.Map);
        Assert.Equal(2, st.Players.Count);
        Assert.Equal("Player", st.Players[1].name);
        Assert.Equal(0, st.Players[0].ping); // bots report ping 0
        Assert.Null(ServerQuery.Parse("\xff\xff\xff\xffprint\nhello"));
    }

    [Fact]
    public void Portable_servers_default_to_isolated_configs()
    {
        Assert.Equal(Environment.GetEnvironmentVariable("JA_SERVERFORGE_HOME") is { Length: > 0 } env
            ? env : Path.Combine(AppContext.BaseDirectory, "Data"), Profiles.AppStorage.DefaultRoot());
        var server = ServerPresets.Vanilla(null, null);
        Assert.True(server.IsolatedHome);
        Assert.Equal("home", server.ConfigFolder);
        Assert.Equal("home", new ServerInstance().ConfigFolder);
        Assert.Equal(Path.Combine("portable", "base", server.EffectiveConfigFileName),
            ServerConfigBuilder.ConfigPath(server, new GameInstallation(), "portable"));
    }

    [Fact]
    public void Cfg_can_live_in_the_servers_own_home()
    {
        var inst = new GameInstallation { RootPath = Path.GetTempPath(), ModDir = "nicjk" };
        var s = new ServerInstance { Name = "H", ConfigFolder = "home", ConfigFileName = "x.cfg" };
        Assert.Equal(Path.Combine("C:\\h", "nicjk", "x.cfg"), ServerConfigBuilder.ConfigPath(s, inst, "C:\\h"));
        // without its own home it falls back to the mod folder
        Assert.Equal(Path.Combine(inst.RootPath, "nicjk", "x.cfg"), ServerConfigBuilder.ConfigPath(s, inst, null));
        var args = ServerConfigBuilder.LaunchArguments(s, inst, "C:\\h");
        Assert.Contains("fs_homepath", args);
        Assert.Equal("2", args[args.IndexOf("logfile") + 1]);
        Assert.Equal(Path.Combine("C:\\h", "nicjk", "qconsole.log"), ServerConfigBuilder.ConsoleLogPath(inst, "C:\\h"));
    }

    [Fact]
    public void Client_side_cvars_are_grouped_apart()
    {
        Assert.Equal(Categorizer.Client, Categorizer.Categorize("cg_drawFPS"));
        Assert.Equal(Categorizer.Client, Categorizer.Categorize("r_mode"));
        Assert.NotEqual(Categorizer.Client, Categorizer.Categorize("sv_fps"));
        Assert.NotEqual(Categorizer.Client, Categorizer.Categorize("g_saberDamageScale"));
    }

    [Fact]
    public void Detection_recognises_nicjk_and_falls_back_to_generic()
    {
        string root = Directory.CreateTempSubdirectory("jasf_det").FullName;
        Directory.CreateDirectory(Path.Combine(root, "base"));
        Directory.CreateDirectory(Path.Combine(root, "nicjk"));
        File.WriteAllText(Path.Combine(root, "nicjkded.x86_64.exe"), "MZ fake NicJK binary");
        File.WriteAllText(Path.Combine(root, "nicjk", "jampgamex86_64.dll"), "MZ\0g_jk2_102sabersystem\0g_gametype\0");
        File.WriteAllText(Path.Combine(root, "nicjk", "a.cfg"), "");
        var inst = InstallationDetector.FromFolder(root);
        Assert.Equal("nicjk", inst.ModDir);
        Assert.Equal("nicjk", inst.DetectedAdapterId);
        Assert.True(inst.DetectionConfidence >= 0.9);
        var cat = GameCatalog.Build(inst);
        Assert.True(cat.CheckedByBinary);
        Assert.Equal(Presence.InBuildBinary, cat.PresenceOf("g_gametype"));
        Assert.Equal(Presence.NotInBuild, cat.PresenceOf("g_manualBlock"));

        string other = Directory.CreateTempSubdirectory("jasf_det2").FullName;
        Directory.CreateDirectory(Path.Combine(other, "base"));
        Directory.CreateDirectory(Path.Combine(other, "MBII"));
        File.WriteAllText(Path.Combine(other, "mbiided.x86.exe"), "MZ");
        File.WriteAllText(Path.Combine(other, "MBII", "x.pk3"), "");
        var mb = InstallationDetector.FromFolder(other);
        Assert.Equal("MBII", mb.ModDir);
        Assert.Equal("generic", mb.DetectedAdapterId);
        // the generic catalog never claims mod-specific systems
        Assert.Empty(GameCatalog.Build(mb).AvailableSaberSystems);
    }
}
