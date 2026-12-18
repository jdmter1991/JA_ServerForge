using System.Text;

namespace JA_ServerForge.Configuration;

/// <summary>How a statement sets a cvar, if it does.</summary>
public enum CfgAssignKind
{
    None,
    /// <summary>set / seta / sets / setu name value</summary>
    SetCommand,
    /// <summary>A bare "name value" line. The engine treats this as a cvar assignment when no command
    /// has that name (Cvar_Command), so it is only an assignment when the name is a known cvar.</summary>
    Bare,
}

/// <summary>One console command inside a cfg line.</summary>
public sealed class CfgStatement
{
    internal CfgStatement(CfgLine line, int start, int length, List<string> tokens)
    {
        Line = line; Start = start; Length = length; Tokens = tokens;
    }

    public CfgLine Line { get; }
    internal int Start { get; set; }
    internal int Length { get; set; }
    public IReadOnlyList<string> Tokens { get; private set; }
    public string Text => Line.Text.Substring(Start, Length);
    public string Verb => Tokens.Count > 0 ? Tokens[0] : "";

    public static readonly string[] SetVerbs = ["set", "seta", "sets", "setu"];

    public bool IsSetCommand => Tokens.Count >= 2 && SetVerbs.Contains(Verb, StringComparer.OrdinalIgnoreCase);

    /// <summary>The cvar this statement sets, using set/seta/sets/setu, or a bare "name value" when
    /// <paramref name="isKnownCvar"/> says the name is a cvar.</summary>
    public (CfgAssignKind kind, string name, string value) GetAssignment(Func<string, bool>? isKnownCvar = null)
    {
        if (IsSetCommand)
            return (CfgAssignKind.SetCommand, Tokens[1], Tokens.Count >= 3 ? Tokens[2] : "");
        if (Tokens.Count >= 1 && isKnownCvar != null && isKnownCvar(Tokens[0]) && Tokens.Count <= 2)
            return (CfgAssignKind.Bare, Tokens[0], Tokens.Count == 2 ? Tokens[1] : "");
        return (CfgAssignKind.None, "", "");
    }

    internal void Replace(string newText)
    {
        Line.ReplaceRange(Start, Length, newText, this);
        Tokens = CfgSyntax.Tokenize(newText);
    }
}

/// <summary>One physical line of a cfg file. Text that isn't a recognised statement (comments, blank space,
/// anything the parser doesn't understand) is kept exactly as it was.</summary>
public sealed class CfgLine
{
    internal CfgLine(string text) { Text = text; }
    public string Text { get; private set; }
    public List<CfgStatement> Statements { get; } = [];
    /// <summary>True when the whole line sits inside a /* */ comment.</summary>
    public bool InBlockComment { get; internal set; }

    internal void ReplaceRange(int start, int length, string replacement, CfgStatement owner)
    {
        Text = Text.Substring(0, start) + replacement + Text.Substring(start + length);
        int delta = replacement.Length - length;
        owner.Length = replacement.Length;
        foreach (var s in Statements)
            if (s != owner && s.Start > start) s.Start += delta;
    }
}

/// <summary>
/// A cfg file read for editing. Reading never runs anything: it only splits the text the way the engine
/// would. Every line keeps its original text, so comments, unknown commands and cvars the program doesn't
/// know about are written back unchanged; only statements that are edited are rewritten.
/// </summary>
public sealed class CfgDocument
{
    public List<CfgLine> Lines { get; } = [];
    public string NewLine { get; set; } = "\r\n";

    public static CfgDocument Load(string path) => Parse(File.ReadAllText(path));

    public static CfgDocument Parse(string text)
    {
        var doc = new CfgDocument();
        if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
        doc.NewLine = text.Contains("\r\n") ? "\r\n" : "\n";
        var rawLines = text.Replace("\r\n", "\n").Split('\n');
        if (rawLines.Length > 0 && rawLines[^1].Length == 0 && text.EndsWith('\n'))
            rawLines = rawLines[..^1];
        bool inBlock = false;
        foreach (var raw in rawLines)
        {
            var line = new CfgLine(raw);
            inBlock = SplitStatements(line, inBlock);
            doc.Lines.Add(line);
        }
        return doc;
    }

    /// <summary>Splits a line at semicolons outside quotes and before comments, as Cbuf_Execute does.
    /// Returns whether a /* comment is still open at the end of the line.</summary>
    private static bool SplitStatements(CfgLine line, bool inBlock)
    {
        string t = line.Text;
        int i = 0, segStart = -1;
        bool quoted = false;
        line.InBlockComment = inBlock;
        void Close(int end)
        {
            if (segStart < 0) return;
            int s = segStart, e = end;
            while (s < e && t[s] <= ' ') s++;
            while (e > s && t[e - 1] <= ' ') e--;
            if (e > s)
            {
                var tokens = CfgSyntax.Tokenize(t.Substring(s, e - s));
                if (tokens.Count > 0) line.Statements.Add(new CfgStatement(line, s, e - s, tokens));
            }
            segStart = -1;
        }
        while (i < t.Length)
        {
            if (inBlock)
            {
                int end = t.IndexOf("*/", i, StringComparison.Ordinal);
                if (end < 0) return true;
                i = end + 2;
                inBlock = false;
                line.InBlockComment = false;
                continue;
            }
            char c = t[i];
            if (!quoted && c == '/' && i + 1 < t.Length && t[i + 1] == '/') { Close(i); return false; }
            if (!quoted && c == '/' && i + 1 < t.Length && t[i + 1] == '*') { Close(i); inBlock = true; i += 2; continue; }
            if (c == '"') quoted = !quoted;
            if (!quoted && c == ';') { Close(i); i++; continue; }
            if (segStart < 0 && c > ' ') segStart = i;
            i++;
        }
        Close(t.Length);
        return inBlock;
    }

    public IEnumerable<CfgStatement> Statements => Lines.SelectMany(l => l.Statements);

    /// <summary>Every cvar assignment in file order. Later assignments win when the file runs.</summary>
    public IEnumerable<(CfgStatement statement, CfgAssignKind kind, string name, string value)> Assignments(Func<string, bool>? isKnownCvar = null)
    {
        foreach (var s in Statements)
        {
            var (kind, name, value) = s.GetAssignment(isKnownCvar);
            if (kind != CfgAssignKind.None) yield return (s, kind, name, value);
        }
    }

    /// <summary>The value each cvar ends up with after the file has run (last assignment wins).</summary>
    public Dictionary<string, string> EffectiveValues(Func<string, bool>? isKnownCvar = null)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in Assignments(isKnownCvar)) d[a.name] = a.value;
        return d;
    }

    /// <summary>Statements that are not cvar assignments (exec, addbot, map, vstr, unknown commands).</summary>
    public IEnumerable<CfgStatement> Commands(Func<string, bool>? isKnownCvar = null)
        => Statements.Where(s => s.GetAssignment(isKnownCvar).kind == CfgAssignKind.None);

    /// <summary>
    /// Sets a cvar. The last statement that sets it is rewritten in place (keeping its verb); earlier ones are
    /// left alone because the last one wins. When nothing sets it yet, a "set" line is appended
    /// (plain "set" rather than "seta", so the value is not archived into the server's own config and can't
    /// leak into the next server started from the same folder).
    /// </summary>
    public void SetCvar(string name, string value, bool infoString = false, Func<string, bool>? isKnownCvar = null, string verbForNew = "set")
    {
        if (!CfgSyntax.IsValidName(name)) throw new CfgValueException($"'{name}' is not a valid cvar name.");
        string quoted = CfgSyntax.Quote(value, infoString);
        var last = Assignments(isKnownCvar).LastOrDefault(a => a.name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (last.statement != null)
        {
            string verb = last.kind == CfgAssignKind.SetCommand ? last.statement.Verb : "set";
            last.statement.Replace($"{verb} {last.name} {quoted}");
            return;
        }
        AppendLine($"{verbForNew} {name} {quoted}");
    }

    /// <summary>Removes every statement that sets the cvar. A line left empty is removed; a line that still
    /// holds other commands or a comment keeps them.</summary>
    public int RemoveCvar(string name, Func<string, bool>? isKnownCvar = null)
    {
        int removed = 0;
        foreach (var a in Assignments(isKnownCvar).Where(a => a.name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            RemoveStatement(a.statement);
            removed++;
        }
        return removed;
    }

    public void RemoveStatement(CfgStatement statement)
    {
        var line = statement.Line;
        string t = line.Text;
        int start = statement.Start, end = statement.Start + statement.Length;
        // take one neighbouring semicolon with the statement
        int j = end;
        while (j < t.Length && t[j] == ' ') j++;
        if (j < t.Length && t[j] == ';') end = j + 1;
        else
        {
            int k = start - 1;
            while (k >= 0 && t[k] == ' ') k--;
            if (k >= 0 && t[k] == ';') start = k;
        }
        line.ReplaceRange(start, end - start, "", statement);
        line.Statements.Remove(statement);
        if (line.Text.Trim().Length == 0 && line.Statements.Count == 0)
            Lines.Remove(line);
    }

    public CfgLine AppendLine(string text)
    {
        var line = new CfgLine(text);
        SplitStatements(line, false);
        Lines.Add(line);
        return line;
    }

    public void AppendComment(string comment) => AppendLine("// " + comment.Replace("\r", " ").Replace("\n", " "));

    public override string ToString()
    {
        var sb = new StringBuilder();
        foreach (var l in Lines) sb.Append(l.Text).Append(NewLine);
        return sb.ToString();
    }

    public void Save(string path) => File.WriteAllText(path, ToString(), new UTF8Encoding(false));
}
