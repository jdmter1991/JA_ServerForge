using System.IO.Compression;

namespace JA_ServerForge.Assets;

/// <summary>A file the game can see, either loose in a folder or inside a pk3.</summary>
public sealed record GameFile(string VirtualPath, string Container, bool InPk3, long Size, int Priority)
{
    public string ContainerName => Path.GetFileName(Container);
    public string SourceLabel => InPk3 ? $"{Path.GetFileName(Path.GetDirectoryName(Container))}/{ContainerName}" : Container;
}

/// <summary>
/// A read-only view of the game's search path: the base folder, then the mod folder; inside each, pk3 files in
/// alphabetical order, then loose files (later entries override earlier ones, as in the engine's FS).
/// pk3 files are only read, never extracted, and entry names are never used as disk paths.
/// </summary>
public sealed class GameFileSystem
{
    public const long MaxTextFileSize = 4 * 1024 * 1024;
    private readonly List<string> _folders;
    private List<GameFile>? _index;

    private readonly bool _jaFolders;

    /// <param name="jaFolders">Also read pk3s in ja_* folders inside each search folder, as NicJK's engine does
    /// (codemp/qcommon/files.cpp, FS_AddGameDirectory): one level deep, sorted by file name with the folder's own.</param>
    public GameFileSystem(IEnumerable<string> searchFoldersLowestFirst, bool jaFolders = false)
    {
        _folders = searchFoldersLowestFirst.Where(Directory.Exists).ToList();
        _jaFolders = jaFolders;
    }

    /// <summary>The pk3s of one search folder in load order (lowest priority first).</summary>
    public static IEnumerable<string> PakFiles(string folder, bool jaFolders)
    {
        var paks = Directory.EnumerateFiles(folder, "*.pk3").ToList();
        if (jaFolders)
            foreach (var d in Directory.EnumerateDirectories(folder).Where(d => Path.GetFileName(d).StartsWith("ja_", StringComparison.OrdinalIgnoreCase)))
                paks.AddRange(Directory.EnumerateFiles(d, "*.pk3"));
        return paks.OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
                   .ThenBy(p => Path.GetRelativePath(folder, p), StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<string> Problems => _problems;
    private readonly List<string> _problems = [];

    public IReadOnlyList<GameFile> Index(CancellationToken ct = default)
    {
        if (_index != null) return _index;
        var list = new List<GameFile>();
        int priority = 0;
        foreach (var folder in _folders)
        {
            foreach (var pk3 in PakFiles(folder, _jaFolders))
            {
                ct.ThrowIfCancellationRequested();
                priority++;
                try
                {
                    using var zip = ZipFile.OpenRead(pk3);
                    foreach (var e in zip.Entries)
                    {
                        if (e.FullName.EndsWith('/')) continue;
                        list.Add(new GameFile(Normalize(e.FullName), pk3, true, e.Length, priority));
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    _problems.Add($"{pk3}: {ex.Message}");
                }
            }
            priority++;
            foreach (var sub in new[] { "maps", "scripts", "botfiles" })
            {
                string d = Path.Combine(folder, sub);
                if (!Directory.Exists(d)) continue;
                foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
                {
                    ct.ThrowIfCancellationRequested();
                    list.Add(new GameFile(Normalize(Path.GetRelativePath(folder, f)), f, false, new FileInfo(f).Length, priority));
                }
            }
        }
        _index = list;
        return list;
    }

    public static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/').ToLowerInvariant();

    /// <summary>The copy of each virtual path the game would use (highest priority wins).</summary>
    public IEnumerable<GameFile> Effective(Func<string, bool> filter, CancellationToken ct = default) =>
        Index(ct).Where(f => filter(f.VirtualPath)).GroupBy(f => f.VirtualPath).Select(g => g.MaxBy(f => f.Priority)!);

    /// <summary>Every copy of matching paths (for duplicate reports).</summary>
    public IEnumerable<GameFile> All(Func<string, bool> filter, CancellationToken ct = default) => Index(ct).Where(f => filter(f.VirtualPath));

    public string? ReadText(GameFile f)
    {
        if (f.Size > MaxTextFileSize) { _problems.Add($"{f.VirtualPath} in {f.SourceLabel} is too large to read ({f.Size} bytes)."); return null; }
        try
        {
            if (!f.InPk3) return File.ReadAllText(f.Container);
            using var zip = ZipFile.OpenRead(f.Container);
            var entry = zip.Entries.FirstOrDefault(e => Normalize(e.FullName) == f.VirtualPath);
            if (entry == null) return null;
            using var s = entry.Open();
            using var r = new StreamReader(s);
            var buf = new char[Math.Min(MaxTextFileSize, Math.Max(16, entry.Length))];
            int n = r.ReadBlock(buf, 0, buf.Length);
            return new string(buf, 0, n);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _problems.Add($"{f.VirtualPath} in {f.SourceLabel}: {ex.Message}");
            return null;
        }
    }
}
