using System.IO.Compression;
using JA_ServerForge.Assets;
using JA_ServerForge.BotManager;
using JA_ServerForge.Configuration;
using JA_ServerForge.MapManager;

namespace JA_ServerForge.Tests;

public class AssetTests
{
    private static string MakeGame()
    {
        string root = Directory.CreateTempSubdirectory("jasf_game").FullName;
        string b = Path.Combine(root, "base"), mod = Path.Combine(root, "mymod");
        Directory.CreateDirectory(b); Directory.CreateDirectory(mod);
        using (var z = ZipFile.Open(Path.Combine(b, "assets0.pk3"), ZipArchiveMode.Create))
        {
            Add(z, "maps/mp/ffa1.bsp", "x");
            Add(z, "maps/mp/duel1.bsp", "x");
            Add(z, "scripts/arenas.arena", "{ map \"mp/ffa1\" longname \"Ffa One\" type \"ffa holocron\" }\n{ map \"mp/duel1\" type \"duel powerduel\" }");
            Add(z, "botfiles/bots.txt", "{ name \"Kyle\" model \"kyle/default\" personality \"botfiles/kyle.jkb\" }\n{ name Luke model luke }");
            Add(z, "../evil.txt", "a pk3 entry that tries to leave the folder");
        }
        using (var z = ZipFile.Open(Path.Combine(mod, "zz_mod.pk3"), ZipArchiveMode.Create))
        {
            Add(z, "maps/mp/ffa1.bsp", "override");
            Add(z, "maps/custom/arena.bsp", "x");
            Add(z, "scripts/mybots.bot", "// comment\n{\nname \"Custom Bot\"\nmodel reborn/red\n}\n{ name \"Kyle\" model \"kyle/other\" }");
        }
        File.WriteAllText(Path.Combine(mod, "notazip.pk3"), "this is not a zip file");
        return root;
    }

    private static void Add(ZipArchive z, string name, string content)
    {
        using var w = new StreamWriter(z.CreateEntry(name).Open());
        w.Write(content);
    }

    [Fact]
    public void Maps_are_found_with_arena_info_and_overrides()
    {
        string root = MakeGame();
        var fs = new GameFileSystem([Path.Combine(root, "base"), Path.Combine(root, "mymod")]);
        var r = MapScanner.Scan(fs);
        Assert.Equal(["custom/arena", "mp/duel1", "mp/ffa1"], r.Maps.Select(m => m.Name).ToArray());
        var ffa1 = r.Maps.Single(m => m.Name == "mp/ffa1");
        Assert.Equal("Ffa One", ffa1.LongName);
        Assert.Equal(["ffa", "holocron"], ffa1.Types);
        Assert.Equal(2, ffa1.Copies);
        Assert.Contains("zz_mod.pk3", ffa1.Source); // the mod's copy wins
        Assert.Contains(r.Problems, p => p.Contains("notazip.pk3"));
        // nothing was extracted
        Assert.False(File.Exists(Path.Combine(root, "evil.txt")));
    }

    [Fact]
    public void Bots_are_found_and_duplicates_marked()
    {
        string root = MakeGame();
        var fs = new GameFileSystem([Path.Combine(root, "base"), Path.Combine(root, "mymod")]);
        var r = BotScanner.Scan(fs);
        Assert.Equal(["Kyle", "Luke", "Custom Bot", "Kyle"], r.Bots.Select(b => b.Name).ToArray());
        Assert.Equal("kyle", r.Bots[0].ModelName);
        Assert.Equal("reborn", r.Bots[2].ModelName);
        Assert.Equal("red", r.Bots[2].Skin);
        Assert.False(r.Bots[0].Shadowed);
        Assert.True(r.Bots[3].Shadowed); // the game uses the first Kyle
    }

    private const string BotListText = """
        // Bots for the test server
        addbot "NicSithSidious Vanilla" 5
        addbot "Kyle Katarn" 4 red 0 "Kyle Two" // trailing note
        //addbot "Enragedboss_WoW" 5

        set bot_minplayers 0
        addbot Reborn
        """;

    [Fact]
    public void Bot_lists_round_trip_exactly()
    {
        var list = BotList.Parse(BotListText);
        Assert.Equal(BotListText.Replace("\r\n", "\n") + "\n", list.ToString().Replace("\r\n", "\n"));
        Assert.Equal(4, list.Bots.Count());
        Assert.Equal(3, list.EnabledBots.Count());
        var kyle = list.Bots.ElementAt(1);
        Assert.Equal(("Kyle Katarn", "4", "red", "0", "Kyle Two"), (kyle.Name, kyle.Skill, kyle.Team, kyle.DelayMs, kyle.AltName));
        Assert.Equal("// trailing note", kyle.TrailingComment);
        Assert.Equal(BotListItemKind.DisabledBot, list.Bots.ElementAt(2).Kind);
    }

    [Fact]
    public void Bot_lists_can_be_edited_reordered_and_still_parse()
    {
        var list = BotList.Parse(BotListText);
        var reborn = list.Items.Single(i => i.Name == "Reborn");
        list.Items.Remove(reborn);
        list.Items.Insert(1, reborn);
        reborn.Skill = "3"; reborn.Edited = true;
        var disabled = list.Items.Single(i => i.Kind == BotListItemKind.DisabledBot);
        disabled.Kind = BotListItemKind.Bot; disabled.Edited = true;
        list.Items.Add(new BotListItem { Kind = BotListItemKind.Bot, Name = "Alora", Skill = "2", Edited = true });
        string text = list.ToString();
        var again = BotList.Parse(text);
        Assert.Equal(["Reborn", "NicSithSidious Vanilla", "Kyle Katarn", "Enragedboss_WoW", "Alora"], again.EnabledBots.Select(b => b.Name).ToArray());
        Assert.Contains("set bot_minplayers 0", text);
        Assert.Contains("// Bots for the test server", text);
        Assert.Contains("addbot \"Reborn\" 3", text);
        Assert.Contains("addbot \"Kyle Katarn\" 4 red 0 \"Kyle Two\" // trailing note", text);
    }

    [Fact]
    public void Bot_list_validation_catches_bad_entries()
    {
        var list = new BotList();
        list.Items.Add(new BotListItem { Kind = BotListItemKind.Bot, Name = "Bad\"Name", Edited = true });
        list.Items.Add(new BotListItem { Kind = BotListItemKind.Bot, Name = "Kyle", Skill = "9", Edited = true });
        list.Items.Add(new BotListItem { Kind = BotListItemKind.Bot, Name = "Luke", Team = "red", Edited = true });
        list.Items.Add(new BotListItem { Kind = BotListItemKind.Bot, Name = "Ghost", Skill = "3", Edited = true });
        var p = list.Validate(n => n != "Ghost");
        Assert.Contains(p, x => x.Contains("Double quotes"));
        Assert.Contains(p, x => x.Contains("from 1 to 5"));
        Assert.Contains(p, x => x.Contains("needs a skill"));
        Assert.Contains(p, x => x.Contains("Ghost") && x.Contains("no bot"));
    }

    [Fact]
    public void Map_cycles_generate_and_import()
    {
        var c = new MapCycle { Name = "Test", Prefix = "rot", Entries = [new() { Map = "mp/ffa1", GameType = "0" }, new() { Map = "mp/duel1", GameType = "3" }, new() { Map = "mp/ffa3" }] };
        var lines = c.ToCfgLines();
        Assert.Contains("set rot1 \"set g_gametype 0; map mp/ffa1; set nextmap vstr rot2\"", lines);
        Assert.Contains("set rot3 \"map mp/ffa3; set nextmap vstr rot1\"", lines);
        Assert.Equal("vstr rot1", lines[^1]);
        var doc = CfgDocument.Parse(string.Join("\n", lines));
        var back = MapCycle.Import(doc)!;
        Assert.Equal(["mp/ffa1", "mp/duel1", "mp/ffa3"], back.Entries.Select(e => e.Map).ToArray());
        Assert.Equal(["0", "3", null], back.Entries.Select(e => e.GameType).ToArray());
        Assert.Equal(CycleEnd.Loop, back.End);
        Assert.Equal("rot", back.Prefix);
    }

    [Fact]
    public void Map_cycle_validation_finds_missing_maps()
    {
        var c = new MapCycle { Entries = [new() { Map = "mp/ffa1" }, new() { Map = "mp/nothere" }, new() { Map = "bad map; quit" }] };
        var p = c.Validate(new HashSet<string>(["mp/ffa1"], StringComparer.OrdinalIgnoreCase));
        Assert.Contains(p, x => x.Contains("mp/nothere") && x.Contains("isn't installed"));
        Assert.Contains(p, x => x.Contains("isn't a valid map name"));
    }

    [Fact]
    public void Users_own_rotation_format_imports()
    {
        string text = "set m1 \"set g_gametype 0; map mp/ffa1; set nextmap vstr m2\"\nset m2 \"set g_gametype 0; map mb2_deathstar; set nextmap vstr m1\"\nvstr m1\n";
        var c = MapCycle.Import(CfgDocument.Parse(text))!;
        Assert.Equal(["mp/ffa1", "mb2_deathstar"], c.Entries.Select(e => e.Map).ToArray());
        Assert.Equal("m", c.Prefix);
    }

    [Fact]
    public void RotationStepsKeepTheirOwnSettings()
    {
        string text = "set d1 \"set g_gametype 3; set timelimit 10; set duel_fraglimit 10; map duel1_reborn; set nextmap vstr d2\"\n" +
                      "set d2 \"set g_gametype 3; set timelimit 10; set duel_fraglimit 10; map mp/duel2; set nextmap vstr d1\"\nset g_autoMapCycle 1\nvstr d1\n";
        var c = MapManager.MapCycle.Import(Configuration.CfgDocument.Parse(text))!;
        Assert.Equal(2, c.Entries.Count);
        Assert.Equal("3", c.Entries[0].GameType);
        Assert.Equal(["timelimit", "duel_fraglimit"], c.Entries[0].Settings.Select(x => x.Name));
        Assert.Contains("set d1 \"set g_gametype 3; set timelimit 10; set duel_fraglimit 10; map duel1_reborn; set nextmap vstr d2\"", c.ToCfgLines());
    }

    [Fact]
    public void JaFoldersLoadLikeTheEngine()
    {
        string root = Directory.CreateTempSubdirectory("jasf_ja").FullName;
        Directory.CreateDirectory(Path.Combine(root, "ja_test"));
        Directory.CreateDirectory(Path.Combine(root, "other"));
        void Pk3(string rel, string text)
        {
            using var z = System.IO.Compression.ZipFile.Open(Path.Combine(root, rel), System.IO.Compression.ZipArchiveMode.Create);
            using var w = new StreamWriter(z.CreateEntry("jaft/which.txt").Open());
            w.Write(text);
        }
        Pk3("zz_a.pk3", "root a");
        Pk3(Path.Combine("ja_test", "zz_b.pk3"), "folder b");
        Pk3(Path.Combine("ja_test", "zz_0.pk3"), "folder 0");
        Pk3(Path.Combine("other", "zz_c.pk3"), "other c");
        var on = new Assets.GameFileSystem([root], jaFolders: true);
        Assert.Equal(["zz_0.pk3", "zz_a.pk3", "zz_b.pk3"], Assets.GameFileSystem.PakFiles(root, true).Select(Path.GetFileName));
        var winner = on.Index().Where(f => f.VirtualPath == "jaft/which.txt").MaxBy(f => f.Priority)!;
        Assert.Equal("zz_b.pk3", Path.GetFileName(winner.Container));
        var off = new Assets.GameFileSystem([root]);
        Assert.Single(off.Index(), f => f.VirtualPath == "jaft/which.txt");
    }
}
