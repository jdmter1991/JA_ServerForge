using System.Text;

namespace JA_ServerForge.Configuration;

/// <summary>
/// The id Tech 3 / OpenJK console syntax, as the engine reads it (codemp/qcommon/cmd.cpp):
/// <list type="bullet">
/// <item>Cbuf_Execute splits the buffer into commands at newlines and at semicolons outside double quotes.
/// A "//" comment runs to the end of the line, and a "/* */" comment can span lines.</item>
/// <item>Cmd_TokenizeString splits one command into tokens: a quoted token runs to the next double quote
/// (there is no escape character), an unquoted token runs to the next whitespace.</item>
/// </list>
/// Because there is no escape character, a value can never contain a double quote, and a semicolon or a line
/// break inside a value would start a new command. <see cref="ValidateValue"/> rejects those characters so that
/// a server name, password or bot name can never inject extra console commands into a generated file.
/// </summary>
public static class CfgSyntax
{
    /// <summary>MAX_CVAR_VALUE_STRING in q_shared.h.</summary>
    public const int MaxCvarValueLength = 255;

    /// <summary>MAX_STRING_CHARS in q_shared.h: the longest command line the tokenizer keeps.</summary>
    public const int MaxCommandLength = 1023;

    /// <summary>Splits one line of text into tokens with Cmd_TokenizeString's rules. Comments end the line.</summary>
    public static List<string> Tokenize(string command)
    {
        var tokens = new List<string>();
        int i = 0, n = command.Length;
        while (i < n)
        {
            while (i < n && command[i] <= ' ') i++;
            if (i >= n) break;
            if (command[i] == '/' && i + 1 < n && command[i + 1] == '/') break;
            if (command[i] == '/' && i + 1 < n && command[i + 1] == '*')
            {
                int end = command.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0) break;
                i = end + 2;
                continue;
            }
            if (command[i] == '"')
            {
                int start = ++i;
                while (i < n && command[i] != '"') i++;
                tokens.Add(command.Substring(start, i - start));
                if (i < n) i++;
                continue;
            }
            var sb = new StringBuilder();
            while (i < n && command[i] > ' ')
            {
                if (command[i] == '"') break;
                if (command[i] == '/' && i + 1 < n && (command[i + 1] == '/' || command[i + 1] == '*')) break;
                sb.Append(command[i++]);
            }
            tokens.Add(sb.ToString());
        }
        return tokens;
    }

    /// <summary>True when the name is a legal cvar or command name (Cvar_ValidateString forbids \ " ;).</summary>
    public static bool IsValidName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 255) return false;
        foreach (char c in name)
        {
            bool ok = char.IsAsciiLetterOrDigit(c) || c == '_' || c == '.' || c == '-';
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>
    /// Returns null when the value can be written safely, otherwise the reason it can't.
    /// <paramref name="infoString"/> is for cvars that go into the server or user info string
    /// (flags S, s or U), where Info_SetValueForKey also refuses a backslash.
    /// </summary>
    public static string? ValidateValue(string? value, bool infoString = false)
    {
        value ??= "";
        if (value.Length > MaxCvarValueLength)
            return $"The value is longer than the engine's limit of {MaxCvarValueLength} characters.";
        foreach (char c in value)
        {
            if (c == '"') return "Double quotes can't be used: the game has no way to escape them.";
            if (c == ';') return "Semicolons can't be used: the game would read the rest as a new command.";
            if (c == '\r' || c == '\n') return "Line breaks can't be used: the game would read the rest as a new command.";
            if (c < ' ') return "Control characters can't be used.";
            if (infoString && c == '\\') return "Backslashes can't be used in a value that goes into the server info.";
        }
        return null;
    }

    /// <summary>Quotes a value for a cfg file. Throws when the value fails <see cref="ValidateValue"/>.</summary>
    public static string Quote(string? value, bool infoString = false)
    {
        var error = ValidateValue(value, infoString);
        if (error != null) throw new CfgValueException(error);
        return "\"" + (value ?? "") + "\"";
    }

    /// <summary>Builds "verb arg1 "arg2" ..." with every argument validated and quoted.</summary>
    public static string BuildCommand(string verb, params string[] args)
    {
        if (!IsValidName(verb)) throw new CfgValueException($"'{verb}' is not a valid command name.");
        var sb = new StringBuilder(verb);
        foreach (var a in args) sb.Append(' ').Append(Quote(a));
        return sb.ToString();
    }

    /// <summary>Removes Quake colour codes (^0 to ^9) from console text.</summary>
    public static string StripColors(string text)
    {
        if (text.IndexOf('^') < 0) return text;
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '^' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])) { i++; continue; }
            sb.Append(text[i]);
        }
        return sb.ToString();
    }
}

public sealed class CfgValueException(string message) : Exception(message);
