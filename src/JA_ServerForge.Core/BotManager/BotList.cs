using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using JA_ServerForge.Configuration;

namespace JA_ServerForge.BotManager;

public enum BotListItemKind { Bot, DisabledBot, Other }

/// <summary>
/// One line of a bot list: an addbot command, an addbot that is commented out, or any other line (comments,
/// blank lines, other commands), which is kept exactly as written.
/// The addbot syntax is the game's (codemp/game/g_bot.c, Svcmd_AddBot_f):
/// addbot &lt;botname&gt; [skill 1-5] [team] [msec delay] [altname].
/// </summary>
public sealed class BotListItem
{
    public BotListItemKind Kind { get; set; }
    public string Name { get; set; } = "";
    /// <summary>1 to 5; may have decimals. Empty uses the game's default.</summary>
    public string? Skill { get; set; }
    /// <summary>red, blue, free or spectator (SetTeam also accepts r, b, s, spec...); empty lets the game pick.</summary>
    public string? Team { get; set; }
    public string? DelayMs { get; set; }
    public string? AltName { get; set; }
    /// <summary>The text of an Other line, or the original line of a bot item that hasn't been edited.</summary>
    public string? OriginalText { get; set; }
    /// <summary>A comment after the command on the same line, kept when the command is rewritten.</summary>
    public string? TrailingComment { get; set; }
    public bool Edited { get; set; }

    public bool IsBot => Kind is BotListItemKind.Bot or BotListItemKind.DisabledBot;

    public BotListItem Clone() => (BotListItem)MemberwiseClone();

    public static readonly string[] Teams = ["", "red", "blue", "free", "spectator"];

    public List<string> Validate()
    {
        var p = new List<string>();
        if (!IsBot) return p;
        if (string.IsNullOrWhiteSpace(Name)) p.Add("The bot has no name.");
        foreach (var (label, v) in new[] { ("name", Name), ("team", Team), ("alternative name", AltName) })
            if (CfgSyntax.ValidateValue(v) is string err) p.Add($"Bot {label}: {err}");
        if (!string.IsNullOrEmpty(Skill) && (!double.TryParse(Skill, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) || s < 1 || s > 5))
            p.Add($"Skill '{Skill}' must be a number from 1 to 5.");
        if (!string.IsNullOrEmpty(DelayMs) && !int.TryParse(DelayMs, out _)) p.Add($"Delay '{DelayMs}' must be whole milliseconds.");
        if (!string.IsNullOrEmpty(AltName) && string.IsNullOrEmpty(DelayMs)) p.Add("An alternative name needs a delay before it (use 0).");
        if ((!string.IsNullOrEmpty(DelayMs) || !string.IsNullOrEmpty(AltName)) && string.IsNullOrEmpty(Team)) p.Add("A delay or alternative name needs a team before it (the arguments are positional).");
        if (!string.IsNullOrEmpty(Team) && string.IsNullOrEmpty(Skill)) p.Add("A team needs a skill before it (the arguments are positional).");
        return p;
    }

    /// <summary>The addbot command for this item.</summary>
    public string BuildCommand()
    {
        var args = new List<string> { Name };
        void Opt(string? v) { if (!string.IsNullOrEmpty(v)) args.Add(v); }
        Opt(Skill); Opt(Team); Opt(DelayMs); Opt(AltName);
        var sb = new StringBuilder("addbot ").Append(CfgSyntax.Quote(args[0]));
        foreach (var a in args.Skip(1))
            sb.Append(' ').Append(a.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-') ? a : CfgSyntax.Quote(a));
        return sb.ToString();
    }

    public string ToLine()
    {
        if (Kind == BotListItemKind.Other) return OriginalText ?? "";
        if (!Edited && OriginalText != null) return OriginalText;
        string cmd = BuildCommand();
        if (Kind == BotListItemKind.DisabledBot) cmd = "//" + cmd;
        return TrailingComment != null ? cmd + " " + TrailingComment : cmd;
    }
}

/// <summary>A bot list cfg (a file of addbot commands, run with exec from a server cfg).</summary>
public sealed partial class BotList
{
    public List<BotListItem> Items { get; } = [];
    public string? FilePath { get; set; }
    public string NewLine { get; set; } = "\r\n";

    public IEnumerable<BotListItem> Bots => Items.Where(i => i.IsBot);
    public IEnumerable<BotListItem> EnabledBots => Items.Where(i => i.Kind == BotListItemKind.Bot);

    [GeneratedRegex(@"^\s*//\s*(?=addbot\b)", RegexOptions.IgnoreCase)]
    private static partial Regex DisabledPrefixRx();

    public static BotList Load(string path)
    {
        var list = Parse(File.ReadAllText(path));
        list.FilePath = path;
        return list;
    }

    public static BotList Parse(string text)
    {
        var list = new BotList();
        var doc = CfgDocument.Parse(text);
        list.NewLine = doc.NewLine;
        foreach (var line in doc.Lines)
        {
            var item = ParseLine(line);
            list.Items.Add(item);
        }
        return list;
    }

    private static BotListItem ParseLine(CfgLine line)
    {
        string t = line.Text;
        var other = new BotListItem { Kind = BotListItemKind.Other, OriginalText = t };
        // a commented-out addbot
        var dis = DisabledPrefixRx().Match(t);
        if (dis.Success && line.Statements.Count == 0)
        {
            var inner = CfgDocument.Parse(t[(dis.Index + dis.Length)..]).Lines.FirstOrDefault();
            if (inner != null && inner.Statements.Count == 1 && FromTokens(inner.Statements[0].Tokens) is BotListItem d)
            {
                d.Kind = BotListItemKind.DisabledBot;
                d.OriginalText = t;
                return d;
            }
            return other;
        }
        if (line.InBlockComment || line.Statements.Count != 1) return other;
        var st = line.Statements[0];
        if (!st.Verb.Equals("addbot", StringComparison.OrdinalIgnoreCase)) return other;
        var item = FromTokens(st.Tokens);
        if (item == null) return other;
        item.OriginalText = t;
        string after = t[(st.Text.Length + t.IndexOf(st.Text, StringComparison.Ordinal))..].Trim();
        if (after.Length > 0) item.TrailingComment = after;
        return item;
    }

    private static BotListItem? FromTokens(IReadOnlyList<string> tokens)
    {
        if (tokens.Count < 2 || !tokens[0].Equals("addbot", StringComparison.OrdinalIgnoreCase)) return null;
        return new BotListItem
        {
            Kind = BotListItemKind.Bot,
            Name = tokens[1],
            Skill = tokens.Count > 2 ? tokens[2] : null,
            Team = tokens.Count > 3 ? tokens[3] : null,
            DelayMs = tokens.Count > 4 ? tokens[4] : null,
            AltName = tokens.Count > 5 ? tokens[5] : null,
        };
    }

    public List<string> Validate(Func<string, bool>? botExists = null)
    {
        var problems = new List<string>();
        int n = 0;
        foreach (var b in Bots)
        {
            n++;
            foreach (var p in b.Validate()) problems.Add($"#{n} {b.Name}: {p}");
            if (botExists != null && b.Kind == BotListItemKind.Bot && !string.IsNullOrEmpty(b.Name) && !botExists(b.Name))
                problems.Add($"#{n} {b.Name}: no bot with this name was found in the installation.");
        }
        return problems;
    }

    public override string ToString()
    {
        var sb = new StringBuilder();
        foreach (var i in Items) sb.Append(i.ToLine()).Append(NewLine);
        return sb.ToString();
    }
}
