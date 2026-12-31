using JA_ServerForge.Configuration;

namespace JA_ServerForge.Tests;

public class ConfigurationTests
{
    [Fact]
    public void Managed_cfg_retains_one_previous_version_across_saves_and_restore()
    {
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        var svc = new BackupService(Path.Combine(dir, "backups"));
        string path = Path.Combine(dir, "custom.cfg");
        Assert.Null(svc.SafeWrite(path, "first", "new", "one"));
        var first = svc.SafeWrite(path, "second", "save", "one")!;
        var last = svc.SafeWrite(path, "third", "reset", "one")!;
        Assert.False(Directory.Exists(Path.GetDirectoryName(first.BackupPath)));
        Assert.Null(svc.SafeWrite(path, "third", "unchanged", "one"));
        Assert.Equal(last, Assert.Single(svc.List()));
        Assert.Equal("second", File.ReadAllText(last.BackupPath));
        svc.Restore(last);
        Assert.Equal("second", File.ReadAllText(path));
        var undo = Assert.Single(svc.List());
        Assert.False(File.Exists(last.BackupPath));
        Assert.Equal("third", File.ReadAllText(undo.BackupPath));
        svc.Restore(undo);
        Assert.Equal("third", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(Path.Combine(dir, "backups"), "*.cfg", SearchOption.AllDirectories));
    }

    [Fact]
    public void Legacy_cfgs_match_by_full_path_and_profiles_by_id_without_pruning_bot_lists()
    {
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        var svc = new BackupService(Path.Combine(dir, "backups"));
        string a = Path.Combine(dir, "one", "server.cfg");
        string b = Path.Combine(dir, "two", "server.cfg");
        string bots = Path.Combine(dir, "bots.cfg");
        foreach (var path in new[] { a, b, bots })
            foreach (var text in new[] { "v1", "v2", "v3" }) svc.SafeWrite(path, text, "legacy");

        svc.SafeWrite(a, "v4", "save", "one");
        Assert.Single(svc.List(), e => e.OriginalPath == a);
        var previous = svc.List().Last(e => e.OriginalPath == b);
        svc.Restore(previous, "two");
        Assert.Equal("v2", File.ReadAllText(b));
        Assert.Equal("v3", File.ReadAllText(Assert.Single(svc.List(), e => e.ServerId == "two").BackupPath));
        string renamed = Path.Combine(dir, "new-name.cfg");
        File.Move(a, renamed);
        svc.SafeWrite(renamed, "v5", "save", "one");
        Assert.Equal(renamed, Assert.Single(svc.List(), e => e.ServerId == "one").OriginalPath);
        Assert.Equal(2, svc.List().Count(e => e.OriginalPath == bots));
        Assert.Equal(4, svc.List().Count);
        Assert.All(svc.List(), e => Assert.True(File.Exists(e.BackupPath)));
    }

    [Fact]
    public void Corrupt_index_does_not_destroy_the_cfg_or_previous_copy()
    {
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        string root = Path.Combine(dir, "backups");
        var svc = new BackupService(root);
        string file = Path.Combine(dir, "server.cfg");
        File.WriteAllText(file, "first");
        var old = svc.SafeWrite(file, "second", "save", "one")!;
        File.WriteAllText(Path.Combine(root, "index.json"), "{");
        Assert.Throws<IOException>(() => svc.SafeWrite(file, "third", "save", "one"));
        Assert.Equal("second", File.ReadAllText(file));
        Assert.Equal("first", File.ReadAllText(old.BackupPath));
        Assert.Empty(Directory.GetFiles(dir, "*.jasf-tmp"));
    }

    [Theory]
    [InlineData("bots_mixed.cfg", "Saving bot list")]
    [InlineData("rotation.cfg", "Exporting rotation")]
    public void List_saves_and_restores_keep_one_undo_per_full_path(string name, string reason)
    {
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        var svc = new BackupService(Path.Combine(dir, "backups"));
        string a = Path.Combine(dir, "one", name), b = Path.Combine(dir, "two", name);
        string server = Path.Combine(dir, "server.cfg");
        svc.SafeWrite(server, "one", "save", "profile");
        var profile = svc.SafeWrite(server, "two", "save", "profile");
        foreach (var path in new[] { a, b })
        {
            foreach (var value in new[] { "first", "second", "third" })
                svc.SafeWrite(path, value, reason); // pre-upgrade history
        }
        var latest = svc.SafeWrite(a, "fourth", reason, keepByPath: true)!;
        Assert.Null(svc.SafeWrite(a, "fourth", reason, keepByPath: true));
        Assert.Equal("third", File.ReadAllText(latest.BackupPath));
        svc.Restore(latest);
        Assert.Equal("third", File.ReadAllText(a));
        Assert.Equal("fourth", File.ReadAllText(Assert.Single(svc.List(), e => e.OriginalPath == a).BackupPath));
        Assert.Equal(2, svc.List().Count(e => e.OriginalPath == b));
        svc.Restore(svc.List().Last(e => e.OriginalPath == b));
        Assert.Equal("second", File.ReadAllText(b));
        Assert.Equal("third", File.ReadAllText(Assert.Single(svc.List(), e => e.OriginalPath == b).BackupPath));
        Assert.Contains(profile, svc.List());
        Assert.Equal(3, Directory.GetDirectories(Path.Combine(dir, "backups")).Length);
    }

    [Fact]
    public void Editor_snapshots_share_the_list_history_and_skip_duplicate_opens()
    {
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        var svc = new BackupService(Path.Combine(dir, "backups"));
        string path = Path.Combine(dir, "bots.cfg");
        File.WriteAllText(path, "old");
        var old = svc.Backup(path, "Before editing in Notepad")!;
        File.WriteAllText(path, "current");
        var snapshot = svc.BackupForEdit(path)!;
        Assert.False(File.Exists(old.BackupPath));
        Assert.Equal(snapshot, svc.BackupForEdit(path));
        File.WriteAllText(path, "edited");
        svc.SafeWrite(path, "new", "Saving bot list", keepByPath: true);
        Assert.False(File.Exists(snapshot.BackupPath));
        Assert.Equal("edited", File.ReadAllText(Assert.Single(svc.List()).BackupPath));
    }

    private const string Sample = """
        // Server Identity
        seta sv_hostname "NicJK Unlimited (Base JKA saber)"
        seta g_motd "Welcome to the server!"
        seta dedicated 2

        rconpassword ""
        set g_gametype 0        // Default FFA
        seta sv_maxclients "32"; seta fraglimit 200
        /* block
           comment */ seta g_inactivity 0
        unknown_command "keep me" 5
        set m1 "set g_gametype 0; map mp/ffa1; set nextmap vstr m2"
        vstr m1
        exec bots_tested.cfg
        """;

    [Fact]
    public void Tokenizer_follows_the_engine()
    {
        Assert.Equal(["seta", "sv_hostname", "a b c"], CfgSyntax.Tokenize("seta sv_hostname \"a b c\""));
        Assert.Equal(["set", "x", "1"], CfgSyntax.Tokenize("set x 1 // comment"));
        Assert.Equal(["set", "x", "a//b"], CfgSyntax.Tokenize("set x \"a//b\""));
        Assert.Equal(["set", "x", ""], CfgSyntax.Tokenize("set x \"\""));
        Assert.Equal(["a", "b"], CfgSyntax.Tokenize("a /* c */ b"));
    }

    [Fact]
    public void Parses_assignments_commands_and_semicolons()
    {
        var doc = CfgDocument.Parse(Sample);
        var v = doc.EffectiveValues(n => n == "rconpassword");
        Assert.Equal("NicJK Unlimited (Base JKA saber)", v["sv_hostname"]);
        Assert.Equal("32", v["sv_maxclients"]);
        Assert.Equal("200", v["fraglimit"]);
        Assert.Equal("0", v["g_gametype"]);
        Assert.Equal("", v["rconpassword"]);
        // a semicolon inside quotes does not split the command
        Assert.Equal("set g_gametype 0; map mp/ffa1; set nextmap vstr m2", v["m1"]);
        // the cvar after a closing block comment on the same line is read
        Assert.Equal("0", v["g_inactivity"]);
        var cmds = doc.Commands(n => n == "rconpassword").Select(s => s.Verb).ToList();
        Assert.Contains("unknown_command", cmds);
        Assert.Contains("vstr", cmds);
        Assert.Contains("exec", cmds);
    }

    [Fact]
    public void Round_trip_is_exact_when_nothing_changes()
    {
        var doc = CfgDocument.Parse(Sample);
        Assert.Equal(Sample.Replace("\r\n", "\n") + "\n", doc.ToString().Replace("\r\n", "\n"));
    }

    [Fact]
    public void Editing_keeps_comments_verbs_and_unknown_lines()
    {
        var doc = CfgDocument.Parse(Sample);
        doc.SetCvar("g_gametype", "3");
        doc.SetCvar("fraglimit", "50");
        doc.SetCvar("g_newthing", "x y");
        string text = doc.ToString();
        Assert.Contains("set g_gametype \"3\"        // Default FFA", text);
        Assert.Contains("seta sv_maxclients \"32\"; seta fraglimit \"50\"", text);
        Assert.Contains("unknown_command \"keep me\" 5", text);
        Assert.Contains("// Server Identity", text);
        Assert.EndsWith("set g_newthing \"x y\"" + doc.NewLine, text);
        Assert.Equal("50", CfgDocument.Parse(text).EffectiveValues()["fraglimit"]);
    }

    [Fact]
    public void Removing_a_cvar_from_a_shared_line_keeps_the_rest()
    {
        var doc = CfgDocument.Parse("seta a 1; seta b 2\nseta c 3\n");
        doc.RemoveCvar("a");
        doc.RemoveCvar("c");
        Assert.Equal("seta b 2", doc.ToString().Trim());
    }

    [Theory]
    [InlineData("My \"server\"")]
    [InlineData("name; quit")]
    [InlineData("line\nbreak")]
    [InlineData("a\rb")]
    [InlineData("tab\there")]
    public void Values_that_could_inject_commands_are_refused(string value)
    {
        Assert.NotNull(CfgSyntax.ValidateValue(value));
        var doc = new CfgDocument();
        Assert.Throws<CfgValueException>(() => doc.SetCvar("sv_hostname", value));
        Assert.Empty(doc.Lines);
    }

    [Fact]
    public void Backslash_is_refused_only_in_info_strings()
    {
        Assert.Null(CfgSyntax.ValidateValue(@"C:\path"));
        Assert.NotNull(CfgSyntax.ValidateValue(@"a\b", infoString: true));
    }

    [Fact]
    public void Too_long_values_are_refused() => Assert.NotNull(CfgSyntax.ValidateValue(new string('x', 300)));

    [Fact]
    public void Malformed_input_does_not_throw()
    {
        var doc = CfgDocument.Parse("seta \"unterminated\nset x \"y\n/* never closed\nset z 1\n;;;\n\"\n");
        Assert.NotNull(doc.ToString());
        Assert.False(doc.EffectiveValues().ContainsKey("z")); // inside the unclosed block comment
    }

    [Fact]
    public void Diff_reports_added_modified_removed_and_commands()
    {
        var before = CfgDocument.Parse("set a 1\nset b 2\nexec x.cfg\n");
        var after = CfgDocument.Parse("set a 1\nset b 3\nset c 4\nexec y.cfg\n");
        var d = ConfigDiff.Compare(before, after);
        Assert.Contains(d.Cvars, c => c.Name == "b" && c.Kind == ChangeKind.Modified && c.OldValue == "2" && c.NewValue == "3");
        Assert.Contains(d.Cvars, c => c.Name == "c" && c.Kind == ChangeKind.Added);
        Assert.Contains(d.Cvars, c => c.Name == "a" && c.Kind == ChangeKind.Unchanged);
        Assert.Equal(["exec y.cfg"], d.AddedCommands);
        Assert.Equal(["exec x.cfg"], d.RemovedCommands);
    }

    [Fact]
    public void Backups_are_made_before_writing_and_can_be_restored()
    {
        string dir = Directory.CreateTempSubdirectory("jasf").FullName;
        string file = Path.Combine(dir, "server.cfg");
        File.WriteAllText(file, "original");
        var svc = new BackupService(Path.Combine(dir, "backups"));
        var entry = svc.SafeWrite(file, "changed", "test");
        Assert.NotNull(entry);
        Assert.Equal("changed", File.ReadAllText(file));
        Assert.Equal("original", File.ReadAllText(entry!.BackupPath));
        svc.Restore(entry);
        Assert.Equal("original", File.ReadAllText(file));
        Assert.Equal(2, svc.List().Count); // the restore backed up "changed" first
    }
}
