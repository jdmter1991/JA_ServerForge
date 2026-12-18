using System.Text.RegularExpressions;
using JA_ServerForge.Configuration;

namespace JA_ServerForge.Metadata;

/// <summary>
/// Reads the output of the engine's "cvarlist" and "cmdlist" commands (codemp/qcommon/cvar.cpp, Cvar_List_f).
/// A cvarlist line is nine flag columns (S s U R I A L C ?), the name, and the value in quotes; an optional
/// indented line below it holds the description. This works on a saved console log or qconsole.log too.
/// </summary>
public static partial class RuntimeCvarList
{
    [GeneratedRegex(@"^(?<flags>[Ss U R I A L C\?]{9}) (?<name>[^\s=]+) = ""(?<value>[^""]*)""(?:, latched = ""(?<latched>[^""]*)"")?\s*$")]
    private static partial Regex LineRx();

    [GeneratedRegex(@"^\s*(?<n>\d+) total cvars")]
    private static partial Regex TotalRx();

    [GeneratedRegex(@"^\s*(?<n>\d+) (total )?commands")]
    private static partial Regex CommandsTotalRx();

    // cmdlist prints " name - description" (OpenJK) or " name" (older engines)
    [GeneratedRegex(@"^ (?<name>[\w\+\-\.]+)(?: - (?<desc>.*))?$")]
    private static partial Regex CmdLineRx();

    private static readonly (int col, char ch, string flag)[] Columns =
    [
        (0, 'S', "SERVERINFO"), (1, 's', "SYSTEMINFO"), (2, 'U', "USERINFO"), (3, 'R', "ROM"), (4, 'I', "INIT"),
        (5, 'A', "ARCHIVE"), (6, 'L', "LATCH"), (7, 'C', "CHEAT"), (8, '?', "USER_CREATED"),
    ];

    public sealed record Result(List<CvarInfo> Cvars, List<CommandInfo> Commands, int? ReportedTotal);

    public static Result Parse(IEnumerable<string> lines, string sourceDescription)
    {
        var cvars = new List<CvarInfo>();
        var commands = new List<CommandInfo>();
        int? total = null;
        CvarInfo? last = null;
        bool inCmdList = false;
        var cmdBuffer = new List<string>();
        var cmdDescBuffer = new List<(string name, string? desc)>();
        foreach (var raw in lines)
        {
            string line = CfgSyntax.StripColors(raw.TrimEnd('\r'));
            // dedicated servers prefix nothing, but saved logs may carry timestamps: strip a leading "hh:mm " or similar
            var m = LineRx().Match(line);
            if (!m.Success)
            {
                var stripped = Regex.Replace(line, @"^\s*\d+:\d+(:\d+)?\s+", "");
                m = LineRx().Match(stripped);
                if (m.Success) line = stripped;
            }
            if (m.Success)
            {
                string flags = m.Groups["flags"].Value;
                var info = new CvarInfo
                {
                    Name = m.Groups["name"].Value,
                    Default = m.Groups["value"].Value,
                    Confidence = Confidence.Runtime,
                    Sources = [new SourceRef { Kind = "cvarlist", File = sourceDescription }],
                };
                foreach (var (col, ch, flag) in Columns)
                    if (flags[col] == ch) info.Flags.Add(flag);
                if (m.Groups["latched"].Success) info.Notes = $"A latched value \"{m.Groups["latched"].Value}\" was waiting when the list was taken.";
                cvars.Add(info);
                last = info;
                inCmdList = false;
                continue;
            }
            if (last != null && line.StartsWith("          ") && line.Trim().Length > 0 && last.Description == null)
            {
                last.Description = line.Trim();
                last = null;
                continue;
            }
            last = null;
            var t = TotalRx().Match(line);
            if (t.Success) { total = int.Parse(t.Groups["n"].Value); inCmdList = true; cmdBuffer.Clear(); continue; }
            var ct = CommandsTotalRx().Match(line);
            if (ct.Success && inCmdList)
            {
                foreach (var (name, desc) in cmdDescBuffer)
                    commands.Add(new CommandInfo { Name = name, Description = desc, Confidence = Confidence.Runtime, Sources = [new SourceRef { Kind = "cmdlist", File = sourceDescription }] });
                cmdDescBuffer.Clear();
                inCmdList = false;
                continue;
            }
            if (line.Trim() == "cmdlist" || line.TrimStart().StartsWith("]cmdlist")) { inCmdList = true; cmdDescBuffer.Clear(); continue; }
            if (inCmdList && CmdLineRx().Match(line) is { Success: true } cm)
                cmdDescBuffer.Add((cm.Groups["name"].Value, cm.Groups["desc"].Success ? cm.Groups["desc"].Value.Trim() : null));
        }
        return new Result(cvars, commands, total);
    }

    public static Result ParseFile(string path) => Parse(File.ReadLines(path), Path.GetFileName(path));
}
