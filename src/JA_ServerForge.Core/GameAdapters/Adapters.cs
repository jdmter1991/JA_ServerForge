using JA_ServerForge.Metadata;

namespace JA_ServerForge.GameAdapters;

/// <summary>
/// Knowledge about one game or mod. Adapters only describe; everything they claim is checked against the
/// selected build (runtime cvar list, or the strings in its binaries) in <see cref="GameCatalog"/>.
/// New mods plug in by adding an adapter and, optionally, a packaged manifest.
/// </summary>
public interface IGameAdapter
{
    string Id { get; }
    string DisplayName { get; }
    /// <summary>Scores how well this adapter matches. 0 = not this game.</summary>
    DetectionResult Detect(GameInstallation installation, InstallationEvidence evidence);
    /// <summary>The manifest this adapter starts from (packaged), or an empty one.</summary>
    CapabilityManifest LoadManifest();
    /// <summary>A short note shown with the adapter, e.g. how its metadata was obtained.</summary>
    string MetadataNote { get; }
}

/// <summary>What the detector found on disk, shared by all adapters so files are read once.</summary>
public sealed class InstallationEvidence
{
    public string ExeName { get; init; } = "";
    public HashSet<string> ExeStrings { get; init; } = [];
    public string? GameModulePath { get; init; }
    public HashSet<string> GameModuleStrings { get; init; } = [];
    public IReadOnlyList<string> ModFolders { get; init; } = [];

    public bool AnyContains(string text) => BinaryStrings.ContainsText(ExeStrings, text) || BinaryStrings.ContainsText(GameModuleStrings, text);
    public bool HasCvarString(string name) => ExeStrings.Contains(name) || GameModuleStrings.Contains(name);
}

public sealed class NicJKAdapter : IGameAdapter
{
    public const string AdapterId = "nicjk";
    public string Id => AdapterId;
    public string DisplayName => "NicJK";
    public string MetadataNote => "Options read from the NicJK source code, with hand-checked saber systems and blocking modes. The selected build is checked against them.";

    public DetectionResult Detect(GameInstallation inst, InstallationEvidence ev)
    {
        var e = new List<string>();
        double score = 0;
        if (ev.ExeStrings.Count == 0 || !(ev.AnyContains("NicJK") ||
            ev.HasCvarString("g_jka_jk2_102sabersystem") || ev.HasCvarString("g_forceBothSides")))
            return new DetectionResult(Id, 0, e);
        if (ev.ExeName.StartsWith("nicjk", StringComparison.OrdinalIgnoreCase)) { score += 0.4; e.Add($"The executable is named {ev.ExeName}."); }
        if (ev.AnyContains("NicJK")) { score += 0.3; e.Add("The binaries contain the text \"NicJK\"."); }
        if (string.Equals(inst.ModDir, "nicjk", StringComparison.OrdinalIgnoreCase)) { score += 0.1; e.Add("The mod folder is \"nicjk\"."); }
        foreach (var cv in new[] { "g_jk2_102sabersystem", "g_jka_jk2_102sabersystem", "g_manualBlock", "g_mb2manualblock" })
            if (ev.HasCvarString(cv)) { score += 0.2; e.Add($"The game module knows the NicJK cvar {cv}."); break; }
        return new DetectionResult(Id, Math.Min(score, 1.0), e);
    }

    public CapabilityManifest LoadManifest() => PackagedManifests.LoadCopy(PackagedManifests.NicJK) ?? new CapabilityManifest { GameId = Id, DisplayName = DisplayName };
}

public sealed class OpenJKAdapter : IGameAdapter
{
    public const string AdapterId = "openjk";
    public string Id => AdapterId;
    public string DisplayName => "OpenJK";
    public string MetadataNote => "Options read from the upstream OpenJK source code. The selected build is checked against them.";

    public DetectionResult Detect(GameInstallation inst, InstallationEvidence ev)
    {
        var e = new List<string>();
        double score = 0;
        if (ev.ExeName.StartsWith("openjk", StringComparison.OrdinalIgnoreCase)) { score += 0.5; e.Add($"The executable is named {ev.ExeName}."); }
        if (BinaryStrings.ContainsText(ev.ExeStrings, "OpenJK")) { score += 0.4; e.Add("The executable contains the text \"OpenJK\"."); }
        return new DetectionResult(Id, Math.Min(score, 0.9), e);
    }

    public CapabilityManifest LoadManifest() => PackagedManifests.LoadCopy(PackagedManifests.OpenJK) ?? new CapabilityManifest { GameId = Id, DisplayName = DisplayName };
}

public sealed class BaseJKAAdapter : IGameAdapter
{
    public const string AdapterId = "basejka";
    public string Id => AdapterId;
    public string DisplayName => "Base Jedi Academy";
    public string MetadataNote => "Base JKA's game code is not public in its original form; the option list comes from OpenJK, which keeps base JKA's cvars. Options the selected build doesn't have are hidden once the build is checked.";

    public DetectionResult Detect(GameInstallation inst, InstallationEvidence ev)
    {
        var e = new List<string>();
        double score = 0;
        if (ev.ExeName.Equals("jampDed.exe", StringComparison.OrdinalIgnoreCase) || ev.ExeName.Equals("linuxjampded", StringComparison.OrdinalIgnoreCase))
        { score += 0.6; e.Add($"The executable is the original {ev.ExeName}."); }
        if (string.IsNullOrEmpty(inst.ModDir) || inst.ModDir.Equals("base", StringComparison.OrdinalIgnoreCase)) { score += 0.1; e.Add("No mod folder is selected."); }
        return new DetectionResult(Id, Math.Min(score, 0.8), e);
    }

    public CapabilityManifest LoadManifest()
    {
        var m = PackagedManifests.LoadCopy(PackagedManifests.OpenJK) ?? new CapabilityManifest();
        m.GameId = Id; m.DisplayName = DisplayName;
        foreach (var c in m.Cvars) if (c.Confidence == Confidence.SourceDerived) c.Notes = (c.Notes == null ? "" : c.Notes + " ") + "Taken from OpenJK's version of the base game code.";
        return m;
    }
}

/// <summary>
/// The fallback for any other Jedi Academy multiplayer mod. It starts from the OpenJK option list with every
/// entry marked unverified, and keeps only what the selected build is shown to have. Runtime discovery or an
/// imported cvar list fills in the mod's own options.
/// </summary>
public sealed class GenericAdapter : IGameAdapter
{
    public const string AdapterId = "generic";
    public string Id => AdapterId;
    public string DisplayName => "Other Jedi Academy mod (generic)";
    public string MetadataNote => "No dedicated support for this mod. Standard id Tech 3 server options are offered when the build is shown to have them; capture the build's cvar list (Game Installations > Discover options) or import one to see its own options.";

    public DetectionResult Detect(GameInstallation inst, InstallationEvidence ev) =>
        new(Id, 0.05, ["Generic support works with any Jedi Academy multiplayer build."]);

    public CapabilityManifest LoadManifest()
    {
        var m = PackagedManifests.LoadCopy(PackagedManifests.OpenJK) ?? new CapabilityManifest();
        m.GameId = Id; m.DisplayName = DisplayName;
        foreach (var c in m.Cvars)
        {
            c.Confidence = Confidence.Unverified;
            c.Notes = "Standard Jedi Academy option; whether this mod has it is checked against the build.";
        }
        m.Commands.Clear();
        return m;
    }
}

public static class AdapterRegistry
{
    public static IReadOnlyList<IGameAdapter> All { get; } = [new NicJKAdapter(), new OpenJKAdapter(), new BaseJKAAdapter(), new GenericAdapter()];
    public static IGameAdapter Get(string? id) => All.FirstOrDefault(a => a.Id == id) ?? All.Last();
}
