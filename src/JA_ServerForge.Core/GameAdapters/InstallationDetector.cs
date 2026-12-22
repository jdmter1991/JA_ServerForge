using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace JA_ServerForge.GameAdapters;

/// <summary>Finds Jedi Academy installations, their dedicated executables and mod folders, and recognises the game.</summary>
public static partial class InstallationDetector
{
    private static readonly string[] GameModuleNames =
    [
        "jampgamex86_64.dll", "jampgamex86.dll", "jampgame.x86_64.so", "jampgamei386.so", "jampgamex86_64.so", "jampgame.dylib",
    ];

    private static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    /// <summary>Folders where Jedi Academy is commonly installed (Steam libraries, GOG, the CD install).</summary>
    public static IEnumerable<string> CandidateRoots()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var lib in SteamLibraries())
        {
            string p = Path.Combine(lib, "steamapps", "common", "Jedi Academy", "GameData");
            if (Directory.Exists(p) && found.Add(p)) yield return p;
        }
        var extra = new List<string>();
        if (IsWindows)
        {
            foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
            {
                if (string.IsNullOrEmpty(pf)) continue;
                extra.Add(Path.Combine(pf, "LucasArts", "Star Wars Jedi Knight Jedi Academy", "GameData"));
                extra.Add(Path.Combine(pf, "GOG Galaxy", "Games", "Star Wars Jedi Knight - Jedi Academy", "GameData"));
                extra.Add(Path.Combine(pf, "GOG.com", "Star Wars Jedi Knight - Jedi Academy", "GameData"));
            }
        }
        else
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            extra.Add(Path.Combine(home, ".local", "share", "openjk"));
            extra.Add(Path.Combine(home, "jka"));
        }
        foreach (var p in extra)
            if (Directory.Exists(Path.Combine(p, "base")) && found.Add(p)) yield return p;
    }

    [GeneratedRegex(@"""path""\s+""(?<p>[^""]+)""")]
    private static partial Regex VdfPathRx();

    private static IEnumerable<string> SteamLibraries()
    {
        var roots = new List<string>();
        if (IsWindows)
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(pf86)) roots.Add(Path.Combine(pf86, "Steam"));
        }
        else
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            roots.Add(Path.Combine(home, ".local", "share", "Steam"));
            roots.Add(Path.Combine(home, ".steam", "steam"));
        }
        var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in roots)
        {
            if (!Directory.Exists(r)) continue;
            libs.Add(r);
            string vdf = Path.Combine(r, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            try
            {
                foreach (Match m in VdfPathRx().Matches(File.ReadAllText(vdf)))
                    libs.Add(m.Groups["p"].Value.Replace(@"\\", @"\"));
            }
            catch (IOException) { }
        }
        return libs;
    }

    /// <summary>Dedicated server executables in a game folder, best guesses first.</summary>
    public static List<string> FindDedicatedExecutables(string root)
    {
        if (!Directory.Exists(root)) return [];
        var files = Directory.EnumerateFiles(root).Where(f =>
        {
            string n = Path.GetFileName(f).ToLowerInvariant();
            if (n.EndsWith(".bat") || n.EndsWith(".cmd") || n.EndsWith(".dll") || n.EndsWith(".so") || n.EndsWith(".txt")) return false;
            bool ded = n.Contains("ded");
            if (IsWindows) return ded && n.EndsWith(".exe");
            bool exe = n.EndsWith(".exe") || n.EndsWith(".x86_64") || n.EndsWith(".i386") || n.EndsWith(".x86") || !n.Contains('.');
            return ded && exe;
        }).ToList();
        return files.OrderByDescending(f => Path.GetFileName(f).Contains("x86_64", StringComparison.OrdinalIgnoreCase)).ThenBy(f => f).ToList();
    }

    /// <summary>Sub-folders that look like mod folders (they hold pk3 files, cfg files or a game module).</summary>
    public static List<string> FindModFolders(string root, string baseDir = "base")
    {
        if (!Directory.Exists(root)) return [];
        var result = new List<string>();
        foreach (var d in Directory.EnumerateDirectories(root))
        {
            string name = Path.GetFileName(d);
            if (name.Equals(baseDir, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                bool looksLikeMod = Directory.EnumerateFiles(d).Any(f =>
                    f.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) ||
                    GameModuleNames.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase));
                if (looksLikeMod) result.Add(name);
            }
            catch (UnauthorizedAccessException) { }
        }
        return result.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string? FindGameModule(GameInstallation inst)
    {
        foreach (var folder in inst.SearchFolders.Reverse())
            foreach (var name in GameModuleNames)
            {
                string p = Path.Combine(folder, name);
                if (File.Exists(p)) return p;
            }
        return null;
    }

    public static InstallationEvidence GatherEvidence(GameInstallation inst)
    {
        string? module = FindGameModule(inst);
        return new InstallationEvidence
        {
            ExeName = Path.GetFileName(inst.DedicatedExe),
            ExeStrings = File.Exists(inst.DedicatedExe) ? BinaryStrings.Read(inst.DedicatedExe) : [],
            GameModulePath = module,
            GameModuleStrings = module != null ? BinaryStrings.Read(module) : [],
            ModFolders = FindModFolders(inst.RootPath, inst.BaseDir),
        };
    }

    /// <summary>Runs every adapter's detection and stores the best match on the installation.</summary>
    public static (DetectionResult best, IReadOnlyList<DetectionResult> all, InstallationEvidence evidence) Detect(GameInstallation inst)
    {
        var ev = GatherEvidence(inst);
        var results = AdapterRegistry.All.Select(a => a.Detect(inst, ev)).OrderByDescending(r => r.Confidence).ToList();
        var best = results[0];
        inst.DetectedAdapterId = best.AdapterId;
        inst.DetectionConfidence = best.Confidence;
        inst.DetectionEvidence = best.Evidence.ToList();
        if (ev.GameModulePath != null) inst.DetectionEvidence.Add($"Game module: {ev.GameModulePath}");
        else inst.DetectionEvidence.Add("No game module was found in the base or mod folder (it may be inside a pk3, or the build runs another layout).");
        return (best, results, ev);
    }

    /// <summary>Keep metadata, mod paths and runtime captures scoped to one executable.</summary>
    public static GameInstallation ForExecutable(GameInstallation current, string path, IEnumerable<GameInstallation> known)
    {
        path = Path.GetFullPath(path);
        if (!File.Exists(path)) throw new FileNotFoundException("The selected dedicated server is missing.", path);
        if (OperatingSystem.IsWindows() && !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select a dedicated server .exe file.");
        var comparison = IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var folder = Path.GetDirectoryName(path)!;
        // A standalone binary can use the current GameData folder. A different installation brings its own base.
        var root = Directory.Exists(Path.Combine(folder, "base")) ? folder : current.RootPath;
        var saved = known.FirstOrDefault(i => string.Equals(i.DedicatedExe, path, comparison)
            && string.Equals(i.RootPath, root, comparison));
        if (saved != null) return saved;
        return FromFolder(root, path);
    }

    /// <summary>Builds an installation from a folder, picking the first dedicated executable and the most likely mod.</summary>
    public static GameInstallation FromFolder(string root, string? exe = null, string? modDir = null)
    {
        var inst = new GameInstallation { RootPath = Path.GetFullPath(root) };
        var exes = FindDedicatedExecutables(root);
        inst.DedicatedExe = exe ?? exes.FirstOrDefault() ?? "";
        if (inst.DedicatedExe.Length > 0) inst.DedicatedExe = Path.GetFullPath(inst.DedicatedExe);
        if (modDir != null) inst.ModDir = modDir;
        else
        {
            string exeName = Path.GetFileNameWithoutExtension(inst.DedicatedExe).ToLowerInvariant();
            var mods = FindModFolders(root);
            inst.ModDir = mods.FirstOrDefault(m => exeName.StartsWith(m.ToLowerInvariant()) || exeName.Contains(m.ToLowerInvariant()));
        }
        inst.Name = Path.GetFileNameWithoutExtension(inst.DedicatedExe) is { Length: > 0 } n ? $"{n} ({Path.GetFileName(Path.GetDirectoryName(root.TrimEnd('/', '\\')) ?? root)})" : "Jedi Academy";
        Detect(inst);
        return inst;
    }
}
