using JA_ServerForge.Configuration;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;

namespace JA_ServerForge.ServerManager;

public sealed record ConfigPlan(string Path, CfgDocument Document, CfgDocument? Existing, ConfigDiff Diff, List<string> Warnings, List<string> Errors);

/// <summary>
/// Turns a server instance into a cfg file. When the file already exists, it is edited in place: lines the
/// program doesn't manage (comments, unknown cvars, other commands) stay as they are. Only cvars the
/// selected build is shown to have are written, except user-added ones, which are flagged.
/// </summary>
public static class ServerConfigBuilder
{
    public const string ManagedStart = "// --- JA_ServerForge: map rotation and bots (rewritten on save) ---";
    public const string ManagedEnd = "// --- JA_ServerForge: end ---";

    /// <summary>
    /// Where the server cfg goes. "mod" and "base" are folders of the game installation; "home" is the
    /// server's own fs_homepath (when it has one), which the engine searches before the game folder, so the
    /// game folder isn't touched at all.
    /// </summary>
    public static string ConfigPath(ServerInstance s, GameInstallation inst, string? isolatedHome = null)
    {
        if (s.ConfigFolder == "home" && isolatedHome != null)
            return Path.Combine(isolatedHome, string.IsNullOrEmpty(inst.ModDir) ? inst.BaseDir : inst.ModDir, s.EffectiveConfigFileName);
        string folder = s.ConfigFolder == "base" || inst.ModPath == null ? inst.BasePath : inst.ModPath;
        return Path.Combine(folder, s.EffectiveConfigFileName);
    }

    public static ConfigPlan Plan(ServerInstance s, GameInstallation inst, GameCatalog catalog, Func<string, string?> secret, ISet<string>? availableMaps = null, string? isolatedHome = null)
    {
        string path = ConfigPath(s, inst, isolatedHome);
        CfgDocument? existing = File.Exists(path) ? CfgDocument.Load(path) : null;
        var doc = existing != null ? CfgDocument.Parse(existing.ToString()) : NewDocument(s, inst, catalog);
        var warnings = new List<string>();
        var errors = new List<string>();
        Func<string, bool> known = n => catalog.Manifest.HasCvar(n);

        // remove the old managed block (rotation + bot exec); it is rebuilt below
        RemoveManagedBlock(doc);

        var values = new Dictionary<string, string>(s.Cvars, StringComparer.OrdinalIgnoreCase);
        foreach (var name in values.Keys.Where(ServerInstance.IsSecret).ToList())
            values.Remove(name);
        foreach (var name in ServerInstance.SecretNames)
            if (secret(name) is string v) values[name] = v;

        foreach (var (name, value) in values.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (name.Equals("dedicated", StringComparison.OrdinalIgnoreCase) || name.Equals("net_port", StringComparison.OrdinalIgnoreCase))
                continue; // set on the command line, see LaunchArguments
            var info = catalog.Find(name);
            if (info == null) warnings.Add($"{name} isn't a known option of this build; it is written as entered.");
            else if (catalog.PresenceOf(name) == Presence.NotInBuild) { warnings.Add($"{name} is not in this build, so it was left out."); continue; }
            if (info?.IsReadOnly == true) { warnings.Add($"{name} is read-only in the game, so it was left out."); continue; }
            try { doc.SetCvar(name, value, info?.InInfoString ?? false, known); }
            catch (CfgValueException ex) { errors.Add($"{name}: {ex.Message}"); }
        }

        // the managed block: rotation (or a start map) and the bot list
        var managed = new List<string> { ManagedStart };
        if (s.MapCycle is { Entries.Count: > 0 } cycle)
        {
            errors.AddRange(cycle.Validate(availableMaps));
            managed.AddRange(cycle.ToCfgLines());
        }
        else if (!string.IsNullOrWhiteSpace(s.StartMap))
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(s.StartMap, @"^[\w\-/\.]+$")) errors.Add($"'{s.StartMap}' isn't a valid map name.");
            else
            {
                if (availableMaps != null && !availableMaps.Contains(s.StartMap)) errors.Add($"The start map '{s.StartMap}' isn't installed.");
                managed.Add($"map {s.StartMap}");
            }
        }
        else warnings.Add("No start map or rotation: the server will start without loading a map.");
        if (!string.IsNullOrWhiteSpace(s.BotListFile))
        {
            if (CfgSyntax.ValidateValue(s.BotListFile) is string err) errors.Add($"Bot list file: {err}");
            else managed.Add($"exec {CfgSyntax.Quote(s.BotListFile)}");
        }
        foreach (var l in s.ExtraLines)
        {
            if (l.Contains('\r') || l.Contains('\n')) { errors.Add("An extra line contains a line break."); continue; }
            managed.Add(l);
        }
        managed.Add(ManagedEnd);
        foreach (var l in managed) doc.AppendLine(l);

        var diff = ConfigDiff.Compare(existing, doc, known, n => catalog.Find(n) is { IsLatched: true } or { IsInit: true });
        return new ConfigPlan(path, doc, existing, diff, warnings, errors);
    }

    private static CfgDocument NewDocument(ServerInstance s, GameInstallation inst, GameCatalog catalog)
    {
        var doc = new CfgDocument();
        doc.AppendComment($"Server config for \"{s.Name}\", written by JA_ServerForge for {catalog.Adapter.DisplayName}.");
        doc.AppendComment("Settings use \"set\", not \"seta\", so nothing is archived into the server's own config.");
        doc.AppendComment("You can edit this file; lines JA_ServerForge doesn't manage are kept when it saves.");
        doc.AppendLine("");
        return doc;
    }

    private static void RemoveManagedBlock(CfgDocument doc)
    {
        int start = doc.Lines.FindIndex(l => l.Text.Trim() == ManagedStart);
        if (start < 0) return;
        int end = doc.Lines.FindIndex(start, l => l.Text.Trim() == ManagedEnd);
        if (end < 0) end = doc.Lines.Count - 1;
        doc.Lines.RemoveRange(start, end - start + 1);
    }

    /// <summary>
    /// The command line for the dedicated server. dedicated is an INIT cvar (codemp/qcommon/common.cpp) and
    /// must be given at start-up; net_port is also given here so each instance's port is fixed before the
    /// network opens. Arguments are passed as a list, never through a shell.
    /// </summary>
    public static List<string> LaunchArguments(ServerInstance s, GameInstallation inst, string? isolatedHome)
    {
        var args = new List<string> { "+set", "dedicated", ((int)s.Mode).ToString(), "+set", "net_port", s.Port.ToString() };
        // with its own home folder the server also writes its console to qconsole.log there ("logfile 2"
        // flushes every line), which is how JA_ServerForge reads the console of a Windows dedicated server
        if (isolatedHome != null) { args.AddRange(["+set", "fs_homepath", isolatedHome, "+set", "logfile", "2"]); }
        if (!string.IsNullOrEmpty(inst.ModDir) && !inst.ModDir.Equals(inst.BaseDir, StringComparison.OrdinalIgnoreCase))
            args.AddRange(["+set", "fs_game", inst.ModDir]);
        args.AddRange(s.ExtraArguments);
        args.AddRange(["+exec", s.EffectiveConfigFileName]);
        return args;
    }

    /// <summary>The engine's console log of a server with its own home folder.</summary>
    public static string ConsoleLogPath(GameInstallation inst, string isolatedHome) =>
        Path.Combine(isolatedHome, string.IsNullOrEmpty(inst.ModDir) ? inst.BaseDir : inst.ModDir, "qconsole.log");

    /// <summary>A readable form of the command line (secrets can't appear in it: passwords are only in the cfg).</summary>
    public static string DisplayCommandLine(string exe, IEnumerable<string> args) =>
        "\"" + exe + "\" " + string.Join(' ', args.Select(a => a.Contains(' ') ? "\"" + a + "\"" : a));
}
