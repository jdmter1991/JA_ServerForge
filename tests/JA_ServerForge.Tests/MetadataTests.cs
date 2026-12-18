using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;

namespace JA_ServerForge.Tests;

public class MetadataTests
{
    private static CapabilityManifest NicJK => PackagedManifests.LoadCopy(PackagedManifests.NicJK)!;

    [Fact]
    public void Packaged_manifests_load()
    {
        var n = NicJK;
        Assert.Equal("nicjk", n.GameId);
        Assert.True(n.Cvars.Count > 400);
        var o = PackagedManifests.LoadCopy(PackagedManifests.OpenJK)!;
        Assert.True(o.Cvars.Count > 200);
        Assert.Contains(n.Cvars, c => c.Tags.Contains("nicjk"));
        Assert.DoesNotContain(o.Cvars, c => c.Tags.Contains("nicjk"));
    }

    [Fact]
    public void JK2_102_and_jka_jk2_102_are_separate_systems()
    {
        var systems = NicJK.SaberSystems;
        var jk2 = systems.Single(s => s.Id == "jk2_102");
        var jkajk2 = systems.Single(s => s.Id == "jka_jk2_102");
        Assert.NotEqual(jk2.RequiresCvars, jkajk2.RequiresCvars);
        Assert.Contains(jk2.Activate, a => a.Name == "g_jk2_102sabersystem" && a.Value == "1");
        Assert.Contains(jkajk2.Activate, a => a.Name == "g_jka_jk2_102sabersystem" && a.Value == "1");
        Assert.Contains(jkajk2.Activate, a => a.Name == "g_jk2_102sabersystem" && a.Value == "0");
        // the profile table was read from the source
        Assert.True(jkajk2.ProfileOverrides.Count > 20);
        Assert.Contains(jkajk2.ProfileOverrides, a => a.Name == "g_saberDmgDelay_Idle" && a.Value == "350");
        Assert.Empty(jk2.ProfileOverrides);
    }

    [Fact]
    public void No_removed_or_invented_systems()
    {
        var ids = NicJK.SaberSystems.Select(s => s.Id).ToList();
        Assert.Equal(["jka", "jk2_102", "jka_jk2_102"], ids);
        // the latest source has no MB2 cvar; it is only known as a legacy cvar of older builds, so the MB2
        // blocking mode is not offered unless the selected build is shown to have it
        var m = NicJK;
        Assert.Contains("legacy", m.Find("g_mb2manualblock")!.Tags);
        var cat = new GameCatalog { Adapter = new NicJKAdapter(), Manifest = m };
        Assert.DoesNotContain(cat.AvailableBlockModes, b => b.RequiresCvars.Contains("g_mb2manualblock"));
        Assert.Contains(cat.AvailableBlockModes, b => b.RequiresCvars.Contains("g_manualBlock"));
        // an older build that has it (and lacks the new button) gets the MB2 mode and not the button
        cat.PresenceByName["g_mb2manualblock"] = Presence.InBuildBinary;
        cat.PresenceByName["g_manualBlock"] = Presence.NotInBuild;
        Assert.Contains(cat.AvailableBlockModes, b => b.RequiresCvars.Contains("g_mb2manualblock"));
        Assert.DoesNotContain(cat.AvailableBlockModes, b => b.RequiresCvars.Contains("g_manualBlock"));
    }

    [Fact]
    public void A_build_without_a_system_cvar_does_not_offer_that_system()
    {
        var m = NicJK;
        var cat = new GameCatalog { Adapter = new NicJKAdapter(), Manifest = m };
        cat.PresenceByName["g_jka_jk2_102sabersystem"] = Presence.NotInBuild;
        var ids = cat.AvailableSaberSystems.Select(s => s.Id).ToList();
        Assert.DoesNotContain("jka_jk2_102", ids);
        Assert.Contains("jk2_102", ids);
        // selecting JKA must not write the missing cvar
        var jka = cat.AvailableSaberSystems.Single(s => s.Id == "jka");
        Assert.DoesNotContain(cat.ActivationFor(jka), a => a.Name == "g_jka_jk2_102sabersystem");
    }

    [Fact]
    public void Current_system_follows_the_game_priority()
    {
        var cat = new GameCatalog { Adapter = new NicJKAdapter(), Manifest = NicJK };
        var both = new Dictionary<string, string> { ["g_jk2_102sabersystem"] = "1", ["g_jka_jk2_102sabersystem"] = "1" };
        Assert.Equal("jk2_102", cat.CurrentSaberSystem(both.GetValueOrDefault)!.Id);
        var only = new Dictionary<string, string> { ["g_jka_jk2_102sabersystem"] = "1" };
        Assert.Equal("jka_jk2_102", cat.CurrentSaberSystem(only.GetValueOrDefault)!.Id);
        Assert.Equal("jka", cat.CurrentSaberSystem(_ => null)!.Id);
    }

    [Fact]
    public void Bitmasks_match_the_source_enums()
    {
        var m = NicJK;
        var weapons = m.Bitmasks["weapons"];
        Assert.Equal(3, weapons.Single(b => b.Symbol == "WP_SABER").Bit);
        Assert.Equal(0, weapons.Single(b => b.Symbol == "WP_NONE").Bit);
        var force = m.Bitmasks["forcepowers"];
        Assert.Equal(0, force.Single(b => b.Symbol == "FP_HEAL").Bit);
        Assert.Equal(17, force.Single(b => b.Symbol == "FP_SABERTHROW").Bit);
        Assert.DoesNotContain(force, b => b.Symbol!.Contains("FIRST") || b.Symbol.StartsWith("NUM_"));
        Assert.Equal("forcepowers", m.Find("g_forcePowerDisable")!.Bitmask);
        Assert.Equal("weapons", m.Find("g_weaponDisable")!.Bitmask);
        // the value used by the user's base JKA server cfgs: everything off but the saber (bit 3)
        long saberOnly = weapons.Where(b => b.Symbol != "WP_SABER").Aggregate(0L, (acc, b) => acc | b.Mask);
        Assert.Equal(524279, saberOnly);
    }

    [Fact]
    public void Gametype_choices_come_from_the_enum()
    {
        var gt = NicJK.Find("g_gametype")!;
        Assert.Equal(CvarType.Enum, gt.Type);
        Assert.Equal("0", gt.Choices!.Single(c => c.Symbol == "GT_FFA").Value);
        Assert.Equal("3", gt.Choices!.Single(c => c.Symbol == "GT_DUEL").Value);
        Assert.Equal("8", gt.Choices!.Single(c => c.Symbol == "GT_CTF").Value);
    }

    [Fact]
    public void Runtime_cvarlist_is_parsed()
    {
        var lines = new[]
        {
            "S    A    sv_hostname = \"My Server\"",
            "          The server name",
            "    I     dedicated = \"2\"",
            "      L   g_gametype = \"0\", latched = \"3\"",
            "        ? my_custom = \"x\"",
            "",
            "4 total cvars",
        };
        var r = RuntimeCvarList.Parse(lines, "test");
        Assert.Equal(4, r.Cvars.Count);
        Assert.Equal(4, r.ReportedTotal);
        var host = r.Cvars[0];
        Assert.Contains("SERVERINFO", host.Flags);
        Assert.Contains("ARCHIVE", host.Flags);
        Assert.Equal("The server name", host.Description);
        Assert.Contains("INIT", r.Cvars[1].Flags);
        Assert.Contains("LATCH", r.Cvars[2].Flags);
        Assert.Contains("USER_CREATED", r.Cvars[3].Flags);
    }

    [Fact]
    public void New_options_appear_without_code_changes()
    {
        // a cvar the manifest has never heard of, reported by a newer build, becomes available
        var inst = new GameInstallation { RootPath = Path.GetTempPath(), DetectedAdapterId = "nicjk" };
        string list = Path.Combine(Directory.CreateTempSubdirectory("jasf").FullName, "cvarlist.txt");
        File.WriteAllLines(list, ["     A    g_brandNewOption = \"7\"", "S    A    g_jk2_102sabersystem = \"0\"", "2 total cvars"]);
        inst.RuntimeCvarListPath = list;
        var cat = GameCatalog.Build(inst);
        Assert.True(cat.IsAvailable("g_brandNewOption"));
        Assert.Equal(Presence.InBuildRuntime, cat.PresenceOf("g_jk2_102sabersystem"));
        Assert.Equal(Presence.NotInBuild, cat.PresenceOf("g_manualBlock"));
        Assert.DoesNotContain(cat.AvailableSaberSystems, s => s.Id == "jka_jk2_102");
    }
}
