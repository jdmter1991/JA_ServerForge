using System.Text.Json.Serialization;

namespace JA_ServerForge.Metadata;

/// <summary>Where a piece of information came from, from most to least trusted.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Confidence>))]
public enum Confidence
{
    /// <summary>Checked by hand against the source and written into the curated metadata.</summary>
    Confirmed,
    /// <summary>Read automatically from the game's source code.</summary>
    SourceDerived,
    /// <summary>Reported by the running game (cvarlist / cmdlist).</summary>
    Runtime,
    /// <summary>Found in a cfg file the user imported.</summary>
    Imported,
    /// <summary>Added by the user.</summary>
    UserDefined,
    /// <summary>Nothing confirms it.</summary>
    Unverified,
}

[JsonConverter(typeof(JsonStringEnumConverter<CvarType>))]
public enum CvarType { Unknown, Bool, Int, Float, String, Enum, Bitmask }

public sealed class SourceRef
{
    public string Kind { get; set; } = "";
    public string? File { get; set; }
    public int? Line { get; set; }
    public override string ToString() => Line is int l ? $"{Kind}: {File}:{l}" : File != null ? $"{Kind}: {File}" : Kind;
}

public sealed class EnumChoice
{
    public string Value { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Symbol { get; set; }
}

public sealed class BitDef
{
    public int Bit { get; set; }
    public string Symbol { get; set; } = "";
    public string Label { get; set; } = "";
    public long Mask => 1L << Bit;
}

public sealed class CvarInfo
{
    public string Name { get; set; } = "";
    public string? DisplayName { get; set; }
    public string? Description { get; set; }
    public string Category { get; set; } = "Other";
    public CvarType Type { get; set; } = CvarType.Unknown;
    public string? Default { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public List<EnumChoice>? Choices { get; set; }
    /// <summary>For Bitmask cvars: the key of the bit list in <see cref="CapabilityManifest.Bitmasks"/>.</summary>
    public string? Bitmask { get; set; }
    /// <summary>Engine flag names: ARCHIVE, SERVERINFO, SYSTEMINFO, USERINFO, ROM, INIT, LATCH, CHEAT, NORESTART ...</summary>
    public List<string> Flags { get; set; } = [];
    /// <summary>"engine" (server executable) or "game" (game module), when known.</summary>
    public string? Module { get; set; }
    /// <summary>Tags such as "nicjk" (not in upstream OpenJK), "client".</summary>
    public List<string> Tags { get; set; } = [];
    public List<SourceRef> Sources { get; set; } = [];
    public Confidence Confidence { get; set; } = Confidence.Unverified;
    public string? Notes { get; set; }

    [JsonIgnore] public bool IsLatched => Flags.Contains("LATCH");
    [JsonIgnore] public bool IsInit => Flags.Contains("INIT");
    [JsonIgnore] public bool IsReadOnly => Flags.Contains("ROM");
    [JsonIgnore] public bool IsCheat => Flags.Contains("CHEAT");
    [JsonIgnore] public bool InInfoString => Flags.Contains("SERVERINFO") || Flags.Contains("SYSTEMINFO") || Flags.Contains("USERINFO");

    /// <summary>What it takes for a change to apply.</summary>
    [JsonIgnore]
    public string RestartRequirement => IsInit ? "Set at server start only (on the command line or in the first cfg)"
        : IsLatched ? "Applies at the next map change or restart"
        : "Applies immediately";

    [JsonIgnore] public string Label => DisplayName ?? Name;
}

public sealed class CommandInfo
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? Module { get; set; }
    public List<SourceRef> Sources { get; set; } = [];
    public Confidence Confidence { get; set; } = Confidence.Unverified;
}

/// <summary>A cvar value to set, used by saber systems and presets.</summary>
public sealed class CvarAssignment
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>
/// One saber combat system. A system only appears for a build that has every cvar in
/// <see cref="RequiresCvars"/>, so systems removed from a build are never offered for it.
/// </summary>
public sealed class SaberSystemDef
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> RequiresCvars { get; set; } = [];
    /// <summary>Everything that must be set to select this system (including turning the others off).</summary>
    public List<CvarAssignment> Activate { get; set; } = [];
    /// <summary>Settings that only matter for this system.</summary>
    public List<string> RelatedCvars { get; set; } = [];
    public List<string> Notes { get; set; } = [];
    public List<SourceRef> Sources { get; set; } = [];
    public Confidence Confidence { get; set; } = Confidence.Confirmed;
    /// <summary>Name of a source table of values the game uses instead of the cvars' own while this system is on.</summary>
    public string? ProfileTable { get; set; }
    /// <summary>The values from <see cref="ProfileTable"/>, read from the source.</summary>
    public List<CvarAssignment> ProfileOverrides { get; set; } = [];
}

public sealed class FeatureSection
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> RequiresCvars { get; set; } = [];
    public List<string> Cvars { get; set; } = [];
    public List<string> Notes { get; set; } = [];
    public List<SourceRef> Sources { get; set; } = [];
}

/// <summary>Everything known about one game or mod build: its cvars, commands, enums and bit lists.</summary>
public sealed class CapabilityManifest
{
    public const int CurrentSchema = 1;
    public int SchemaVersion { get; set; } = CurrentSchema;
    public string GameId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? BuildId { get; set; }
    public string? SourceCommit { get; set; }
    public DateTime GeneratedUtc { get; set; }
    public string Generator { get; set; } = "";
    public List<CvarInfo> Cvars { get; set; } = [];
    public List<CommandInfo> Commands { get; set; } = [];
    public Dictionary<string, List<EnumChoice>> Enums { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<BitDef>> Bitmasks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<SaberSystemDef> SaberSystems { get; set; } = [];
    /// <summary>Blocking modes and block-related settings (each shown only when the build has its cvars).</summary>
    public List<FeatureSection> BlockModes { get; set; } = [];
    public List<FeatureSection> Sections { get; set; } = [];
    public List<string> Notes { get; set; } = [];

    private Dictionary<string, CvarInfo>? _byName;
    public CvarInfo? Find(string name)
    {
        _byName ??= Cvars.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
        return _byName.GetValueOrDefault(name);
    }
    public bool HasCvar(string name) => Find(name) != null;
    public void InvalidateIndex() => _byName = null;
}
