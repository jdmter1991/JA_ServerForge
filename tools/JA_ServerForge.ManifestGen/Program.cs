using JA_ServerForge.Metadata;

// Builds a capability manifest from an OpenJK-family source tree.
//
//   ManifestGen --source <tree> --id nicjk --name "NicJK" [--upstream <OpenJK g_xcvar.h>] [--curated <file.json>] --out <manifest.json>
//
// --upstream marks every game cvar that the upstream table doesn't have with the tag "nicjk".
// --curated merges hand-checked metadata (saber systems, blocking modes, display names).

var a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (int i = 0; i + 1 < args.Length; i += 2) a[args[i].TrimStart('-')] = args[i + 1];
if (!a.ContainsKey("source") || !a.ContainsKey("out") || !a.ContainsKey("id"))
{
    Console.Error.WriteLine("usage: ManifestGen --source <tree> --id <gameId> --name <display name> [--upstream <g_xcvar.h>] [--curated <json>] [--build <label>] --out <manifest.json>");
    return 2;
}
var scanner = new SourceScanner(a["source"]);
HashSet<string>? upstream = a.TryGetValue("upstream", out var up) ? SourceScanner.ReadXcvarNames(up) : null;
if (up != null) scanner.ReadUpstreamRegistered(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(up)!, "..", "..")));
var m = scanner.Scan(a["id"], a.GetValueOrDefault("name", a["id"]), upstream);
m.BuildId = a.GetValueOrDefault("build");
if (a.TryGetValue("curated", out var curated)) CuratedMerger.Merge(m, curated, a["source"]);
foreach (var l in scanner.Log) Console.WriteLine(l);
Console.WriteLine($"types: {string.Join(", ", m.Cvars.GroupBy(c => c.Type).Select(g => $"{g.Key} {g.Count()}"))}");
Console.WriteLine($"tagged nicjk: {m.Cvars.Count(c => c.Tags.Contains("nicjk"))}");
foreach (var s in m.SaberSystems) Console.WriteLine($"saber system {s.Id}: {s.ProfileOverrides.Count} profile values");
File.WriteAllText(a["out"], ManifestJson.Serialize(m));
Console.WriteLine($"wrote {a["out"]}");
return 0;
