using System.IO.Compression;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.Assets;

/// <summary>
/// Check the actual data markers in separate packs and the combined NicJK archive.
/// JA-compatible humanoid animations alone do not provide the native ROTS combat runtime.
/// </summary>
public static class GamePacks
{
    public const string Rots = "rots", Swtor = "swtor";
    public const string Builder = "NicJK_Pack_Builder.bat in the folder nicjk\\tools";

    /// <summary>One file that each of them has, the same that NicJK's menus ask for, and a part of the names of its pk3s.</summary>
    private static readonly Dictionary<string, (string file, string name, string game)> Known = new()
    {
        [Rots] = ("ext_data/rots/rots.dat", "rots", "Star Wars Episode III: Revenge of the Sith (Xbox)"),
        [Swtor] = ("ext_data/swtorfx.cfg", "swtor", "Star Wars: The Old Republic"),
    };

    public static bool Has(GameInstallation inst, string pack) => Has(inst.SearchFolders, pack);

    public static bool Has(IEnumerable<string> folders, string pack)
    {
        var (file, name, _) = Known[pack];
        foreach (var folder in folders.Where(Directory.Exists))
        {
            if (File.Exists(Path.Combine(folder, file))) return true;
            foreach (var pk3 in GameFileSystem.PakFiles(folder, true).Where(p =>
                         Path.GetFileName(p).Contains(name, StringComparison.OrdinalIgnoreCase) ||
                         Path.GetFileName(p).Equals("japro-assets.pk3", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    using var zip = ZipFile.OpenRead(pk3);
                    if (zip.GetEntry(file) != null || zip.Entries.Any(e => GameFileSystem.Normalize(e.FullName) == file)) return true;
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { }
            }
        }
        return false;
    }

    /// <summary>Those of the packages that are missing.</summary>
    public static List<string> Missing(GameInstallation inst, IEnumerable<string> packs) => packs.Where(p => Known.ContainsKey(p) && !Has(inst, p)).ToList();

    /// <summary>What to do about missing packages; null = nothing is missing.</summary>
    public static string? Hint(IReadOnlyCollection<string> missing) => missing.Count == 0 ? null :
        $"Needs the packs made from your own copy of {string.Join(" and ", missing.Select(p => Known[p].game))}. Make them with {Builder}.";

    /// <summary>What a server made from a built-in preset needs.</summary>
    public static List<string> NeededBy(ServerInstance s, ServerPresetFile presets) =>
        s.PresetId == null ? [] : presets.Presets.FirstOrDefault(p => p.Id == s.PresetId)?.Needs ?? [];
}
