using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace JA_ServerForge.Metadata;

public static class ManifestJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
    };

    public static CapabilityManifest Deserialize(string json)
    {
        var m = JsonSerializer.Deserialize<CapabilityManifest>(json, Options) ?? throw new InvalidDataException("Empty manifest.");
        if (m.SchemaVersion > CapabilityManifest.CurrentSchema)
            throw new InvalidDataException($"The manifest uses schema {m.SchemaVersion}; this version of JA_ServerForge reads up to {CapabilityManifest.CurrentSchema}.");
        m.Enums = new(m.Enums, StringComparer.OrdinalIgnoreCase);
        m.Bitmasks = new(m.Bitmasks, StringComparer.OrdinalIgnoreCase);
        return m;
    }

    public static string Serialize(CapabilityManifest m) => JsonSerializer.Serialize(m, Options);
}

/// <summary>The manifests shipped inside the program (generated from source, see tools/).</summary>
public static class PackagedManifests
{
    public const string NicJK = "nicjk.manifest.json";
    public const string OpenJK = "openjk.manifest.json";

    private static readonly Dictionary<string, CapabilityManifest> Cache = new();

    public static CapabilityManifest? Load(string resourceName)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(resourceName, out var cached)) return cached;
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            if (s == null) return null;
            using var r = new StreamReader(s);
            var m = ManifestJson.Deserialize(r.ReadToEnd());
            Cache[resourceName] = m;
            return m;
        }
    }

    /// <summary>A deep copy, so callers can change it without touching the shared one.</summary>
    public static CapabilityManifest? LoadCopy(string resourceName)
    {
        var m = Load(resourceName);
        return m == null ? null : ManifestJson.Deserialize(ManifestJson.Serialize(m));
    }
}

/// <summary>Merges hand-checked metadata (tools/metadata/*.curated.json) over a manifest read from source.</summary>
public static class CuratedMerger
{
    public static void Merge(CapabilityManifest m, string curatedJsonPath, string? sourceRoot)
    {
        var root = JsonNode.Parse(File.ReadAllText(curatedJsonPath))!.AsObject();
        if (root["saberSystems"] is JsonArray systems)
        {
            m.SaberSystems = systems.Deserialize<List<SaberSystemDef>>(ManifestJson.Options) ?? [];
            foreach (var sys in m.SaberSystems)
            {
                sys.Confidence = Confidence.Confirmed;
                if (sys.ProfileTable != null && sourceRoot != null)
                    sys.ProfileOverrides = ReadProfileTable(sourceRoot, sys.ProfileTable);
            }
        }
        if (root["legacyCvars"] is JsonArray legacy)
        {
            foreach (var node in legacy.OfType<JsonObject>())
            {
                string name = node["name"]!.GetValue<string>();
                if (m.HasCvar(name)) continue;
                var c = new CvarInfo
                {
                    Name = name,
                    Default = node["default"]?.GetValue<string>(),
                    Flags = node["flags"]?.AsArray().Select(f => f!.GetValue<string>()).ToList() ?? [],
                    DisplayName = node["displayName"]?.GetValue<string>(),
                    Description = node["description"]?.GetValue<string>(),
                    Category = node["category"]?.GetValue<string>() ?? "Other",
                    Module = "game",
                    Confidence = Confidence.Confirmed,
                    Tags = ["nicjk", "legacy"],
                    Notes = "From an older NicJK build; shown only when the selected build has it.",
                    Sources = [new SourceRef { Kind = "curated (older build)", File = Path.GetFileName(curatedJsonPath) }],
                };
                if (Enum.TryParse<CvarType>(node["type"]?.GetValue<string>(), out var t)) c.Type = t;
                m.Cvars.Add(c);
            }
            m.InvalidateIndex();
        }
        if (root["internalCvars"] is JsonArray internalNames)
        {   // cvars the game sets for itself (a campaign level change's state): not server options
            var names = internalNames.Select(x => x!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            m.Cvars.RemoveAll(c => names.Contains(c.Name));
            m.InvalidateIndex();
        }
        if (root["blockModes"] is JsonArray modes)
            m.BlockModes = modes.Deserialize<List<FeatureSection>>(ManifestJson.Options) ?? [];
        if (root["cvars"] is JsonObject cvars)
        {
            foreach (var (name, node) in cvars)
            {
                var c = m.Find(name);
                if (c == null || node is not JsonObject o) continue; // curated data only describes cvars the source really has
                if (o["displayName"]?.GetValue<string>() is string dn) c.DisplayName = dn;
                if (o["description"]?.GetValue<string>() is string d) c.Description = d;
                if (o["notes"]?.GetValue<string>() is string n) c.Notes = n;
                if (o["category"]?.GetValue<string>() is string cat) c.Category = cat;
                if (o["type"]?.GetValue<string>() is string t && Enum.TryParse<CvarType>(t, out var ct)) c.Type = ct;
                if (o["min"] is JsonNode mn) c.Min = mn.GetValue<double>();
                if (o["max"] is JsonNode mx) c.Max = mx.GetValue<double>();
                if (o["choices"] is JsonArray ch) c.Choices = ch.Deserialize<List<EnumChoice>>(ManifestJson.Options);
                c.Confidence = Confidence.Confirmed;
                c.Sources.Add(new SourceRef { Kind = "curated", File = Path.GetFileName(curatedJsonPath) });
            }
        }
    }

    /// <summary>Reads a { &amp;cvar, "value" } table such as saberProfile_jkajk2 from the game source.</summary>
    public static List<CvarAssignment> ReadProfileTable(string sourceRoot, string tableName)
    {
        var result = new List<CvarAssignment>();
        string game = Path.Combine(sourceRoot, "codemp", "game");
        if (!Directory.Exists(game)) return result;
        foreach (var file in Directory.EnumerateFiles(game, "*.c"))
        {
            string text = File.ReadAllText(file);
            int i = text.IndexOf(tableName + "[]", StringComparison.Ordinal);
            if (i < 0) continue;
            int open = text.IndexOf('{', i);
            int depth = 0, end = open;
            for (; end < text.Length; end++)
            {
                if (text[end] == '{') depth++;
                else if (text[end] == '}' && --depth == 0) break;
            }
            string body = text.Substring(open + 1, end - open - 1);
            body = Regex.Replace(body, @"//[^\n]*", "");
            foreach (Match mm in Regex.Matches(body, @"\{\s*&\s*(\w+)\s*,\s*""([^""]*)""\s*\}"))
                result.Add(new CvarAssignment { Name = mm.Groups[1].Value, Value = mm.Groups[2].Value });
            break;
        }
        return result;
    }
}
