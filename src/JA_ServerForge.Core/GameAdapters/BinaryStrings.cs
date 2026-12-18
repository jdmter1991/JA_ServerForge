using System.Text;

namespace JA_ServerForge.GameAdapters;

/// <summary>
/// Reads the printable ASCII strings out of an executable or game module (like the "strings" tool).
/// Cvar names are stored as plain strings in the binary, so this shows whether a build knows a cvar
/// without running it. It is weaker evidence than runtime discovery and is labelled that way.
/// </summary>
public static class BinaryStrings
{
    public const long MaxFileSize = 256L * 1024 * 1024;

    public static HashSet<string> Read(string path, int minLength = 4)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > MaxFileSize) return set;
        using var fs = File.OpenRead(path);
        var buf = new byte[1 << 16];
        var sb = new StringBuilder();
        int n;
        while ((n = fs.Read(buf, 0, buf.Length)) > 0)
        {
            for (int i = 0; i < n; i++)
            {
                byte b = buf[i];
                if (b >= 0x20 && b < 0x7f) { sb.Append((char)b); continue; }
                if (sb.Length >= minLength) set.Add(sb.ToString());
                sb.Clear();
            }
        }
        if (sb.Length >= minLength) set.Add(sb.ToString());
        return set;
    }

    public static bool ContainsText(HashSet<string> strings, string text) =>
        strings.Contains(text) || strings.Any(s => s.Contains(text, StringComparison.Ordinal));
}
