using System.Text.Json.Serialization;

namespace JA_ServerForge.GameAdapters;

/// <summary>A Jedi Academy installation (or a dedicated server folder) the user has added.</summary>
public sealed class GameInstallation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Jedi Academy";
    /// <summary>The folder that holds "base" and the mod folders (Steam: ...\Jedi Academy\GameData).</summary>
    public string RootPath { get; set; } = "";
    public string BaseDir { get; set; } = "base";
    /// <summary>The mod folder passed as fs_game, or null for the base game.</summary>
    public string? ModDir { get; set; }
    public string DedicatedExe { get; set; } = "";
    public string? ClientExe { get; set; }
    /// <summary>The adapter picked by detection.</summary>
    public string? DetectedAdapterId { get; set; }
    /// <summary>The adapter the user picked instead, if any.</summary>
    public string? AdapterOverride { get; set; }
    public double DetectionConfidence { get; set; }
    public List<string> DetectionEvidence { get; set; } = [];
    /// <summary>A cvarlist captured from this executable (runtime discovery), stored in the program's data folder.</summary>
    public string? RuntimeCvarListPath { get; set; }
    public DateTime? RuntimeCvarListUtc { get; set; }
    /// <summary>A NicJK (or other OpenJK-family) source tree the user pointed to for a custom build.</summary>
    public string? CustomSourcePath { get; set; }
    public string? Notes { get; set; }

    [JsonIgnore] public string AdapterId => AdapterOverride ?? DetectedAdapterId ?? GenericAdapter.AdapterId;
    [JsonIgnore] public string BasePath => Path.Combine(RootPath, BaseDir);
    [JsonIgnore] public string? ModPath => string.IsNullOrEmpty(ModDir) ? null : Path.Combine(RootPath, ModDir);

    /// <summary>The folders the game searches, lowest priority first (base, then the mod).</summary>
    [JsonIgnore]
    public IReadOnlyList<string> SearchFolders
    {
        get
        {
            var l = new List<string> { BasePath };
            if (ModPath != null && !string.Equals(ModDir, BaseDir, StringComparison.OrdinalIgnoreCase)) l.Add(ModPath);
            return l;
        }
    }

    public List<string> Validate()
    {
        var problems = new List<string>();
        if (!Directory.Exists(RootPath)) problems.Add($"The game folder doesn't exist: {RootPath}");
        else if (!Directory.Exists(BasePath)) problems.Add($"There is no '{BaseDir}' folder in {RootPath}.");
        if (string.IsNullOrWhiteSpace(DedicatedExe)) problems.Add("No dedicated server executable is selected.");
        else if (!File.Exists(DedicatedExe)) problems.Add($"The dedicated server executable doesn't exist: {DedicatedExe}");
        if (ModPath != null && !Directory.Exists(ModPath)) problems.Add($"The mod folder doesn't exist: {ModPath}");
        return problems;
    }
}

public sealed record DetectionResult(string AdapterId, double Confidence, IReadOnlyList<string> Evidence);
