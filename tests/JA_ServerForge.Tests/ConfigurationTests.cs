using JA_ServerForge.Configuration;

namespace JA_ServerForge.Tests;

public class ConfigurationTests
{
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
