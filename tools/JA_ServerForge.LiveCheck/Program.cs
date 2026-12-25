using JA_ServerForge.GameAdapters;
using JA_ServerForge.MapManager;
using JA_ServerForge.Metadata;
using JA_ServerForge.ServerManager;

// End-to-end check against a real dedicated server, without writing into the game folder:
//   LiveCheck <work folder> <game folder> <mod> <exe name>
// 1. runtime discovery (LAN, temporary home), 2. catalog from the build's own cvar list,
// 3. a cfg in the server's own home folder, 4. start in LAN mode with 2 bots and a 2-map rotation,
// 5. RCON status / cvar read / rotation step, 6. stop over RCON.
string work = Path.GetFullPath(args[0]);
var inst = InstallationDetector.FromFolder(args[1], Path.Combine(args[1], args[3]), args[2]);
Directory.CreateDirectory(work);
if (args.Length > 4 && args[4] == "packs") return await PacksCheck.Run(work, inst, args.Length > 5 ? int.Parse(args[5]) : 30, args.Length > 6 ? args[6] : "");
int fails = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }

Console.WriteLine($"Installation: {inst.RootPath}, exe {Path.GetFileName(inst.DedicatedExe)}, mod {inst.ModDir}, detected {inst.DetectedAdapterId} ({inst.DetectionConfidence:P0})");

// 1. discovery
var probe = await RuntimeProbe.RunAsync(inst, "mp/ffa1", Path.Combine(work, "cvarlist.txt"), Path.Combine(work, "probe_home"), new Progress<string>(Console.WriteLine));
Console.WriteLine("Discovery: " + probe.Message);
Check(probe.Success && probe.CvarCount > 300, "runtime discovery lists the build's cvars");
inst.RuntimeCvarListPath = probe.OutputPath;
inst.RuntimeCvarListUtc = DateTime.UtcNow;

// 2. catalog
var cat = GameCatalog.Build(inst);
Console.WriteLine($"Catalog: {cat.AvailableCvars.Count()} available; saber systems: {string.Join(", ", cat.AvailableSaberSystems.Select(s => s.Id))}; block modes: {string.Join(" | ", cat.AvailableBlockModes.Select(b => b.Title))}");
var missing = cat.Manifest.Cvars.Where(c => cat.PresenceOf(c.Name) == Presence.NotInBuild && !c.Tags.Contains("legacy")).Select(c => c.Name).ToList();
Console.WriteLine($"  source cvars this build doesn't have ({missing.Count}): {string.Join(" ", missing.Take(40))}");
var extra = cat.Manifest.Cvars.Where(c => c.Confidence == Confidence.Runtime).Select(c => c.Name).ToList();
Console.WriteLine($"  cvars only the build reported ({extra.Count}): {string.Join(" ", extra.Take(40))}");
Check(cat.CheckedByRuntime, "catalog is checked against the runtime list");
Check(cat.PresenceOf("g_gametype") == Presence.InBuildRuntime, "g_gametype is in the build");

// 3+4. server with own home, cfg in home, 2 bots, rotation
var s = new ServerInstance { Name = "LiveCheck", Mode = HostingMode.Lan, ConfigFolder = "home", IsolatedHome = true, UseRcon = true };
s.Port = Enumerable.Range(29180, 100).First(PortChecker.IsUdpPortFree);
string home = Path.Combine(work, "server_home");
string modFolder = Path.Combine(home, inst.ModDir ?? "base");
Directory.CreateDirectory(modFolder);
File.WriteAllText(Path.Combine(modFolder, "jasf_livecheck_bots.cfg"), "// two bots for the live check\naddbot \"Kyle Katarn\" 2\naddbot \"Reborn\" 2\n");
s.BotListFile = "jasf_livecheck_bots.cfg";
s.Cvars["sv_hostname"] = "JA_ServerForge live check";
s.Cvars["sv_maxclients"] = "8";
s.Cvars["g_gametype"] = "0";
s.Cvars["fraglimit"] = "0";
s.Cvars["timelimit"] = "0";
// pick the jka_jk2_1.02 saber system the way the Saber Combat page does
var sys = cat.AvailableSaberSystems.FirstOrDefault(x => x.Id == "jka_jk2_102");
if (sys != null) foreach (var a in cat.ActivationFor(sys)) s.Cvars[a.Name] = a.Value;
s.MapCycle = new MapCycle { Prefix = "lc_", Entries = [new() { Map = "mp/ffa1" }, new() { Map = "mp/ffa3" }] };
string pw = "lc" + Guid.NewGuid().ToString("N")[..10];
var maps = MapScanner.Scan(new JA_ServerForge.Assets.GameFileSystem(inst.SearchFolders)).Maps.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
var plan = ServerConfigBuilder.Plan(s, inst, cat, n => n == "rconpassword" ? pw : null, maps, home);
Check(plan.Errors.Count == 0, "cfg plan has no errors " + string.Join("; ", plan.Errors));
Check(plan.Path.StartsWith(home), "cfg goes into the server's own home folder: " + plan.Path);
File.WriteAllText(plan.Path, plan.Document.ToString());
var args2 = ServerConfigBuilder.LaunchArguments(s, inst, home);
Console.WriteLine("Command: " + ServerConfigBuilder.DisplayCommandLine(Path.GetFileName(inst.DedicatedExe), args2));
using var proc = new ServerProcess();
proc.Redactions.Add(pw);
proc.Start(inst.DedicatedExe, args2, Path.GetDirectoryName(inst.DedicatedExe)!, Path.Combine(work, "server.log"), ServerConfigBuilder.ConsoleLogPath(inst, home), s.Port);
for (int i = 0; i < 300 && proc.State == ServerState.Starting; i++) await Task.Delay(100);
Check(proc.State == ServerState.Running, $"server reports running (state {proc.State}, map {proc.CurrentMap})");
Check(string.Equals(proc.CurrentMap, "mp/ffa1", StringComparison.OrdinalIgnoreCase), "first rotation map loaded");
await Task.Delay(4000);

// 5. rcon
var rcon = new RconClient("127.0.0.1", s.Port);
string? status = await rcon.SendAsync(pw, "status");
Console.WriteLine("rcon status:\n" + status);
Check(status != null && status.Contains("map") && status.Contains("mp/ffa1"), "RCON status answers");
Check(status != null && status.Contains("Kyle") && status.Contains("Reborn"), "the bot list's two bots joined");
string? host = await rcon.SendAsync(pw, "sv_hostname");
Check(host != null && host.Contains("JA_ServerForge live check"), "the cfg's sv_hostname is in effect: " + host?.Trim());
string? next = await rcon.SendAsync(pw, "nextmap");
Console.WriteLine("nextmap: " + next?.Trim());
await rcon.SendAsync(pw, "vstr nextmap");
for (int i = 0; i < 100 && !string.Equals(proc.CurrentMap, "mp/ffa3", StringComparison.OrdinalIgnoreCase); i++) await Task.Delay(100);
Check(string.Equals(proc.CurrentMap, "mp/ffa3", StringComparison.OrdinalIgnoreCase), "the rotation moves to the second map: " + proc.CurrentMap);
string? bad = await rcon.SendAsync("wrong" + pw, "status");
Check(bad == null || !bad.Contains("players"), "a wrong rcon password is refused: " + bad?.Trim());
Check(proc.Snapshot().Any(l => l.Text.Contains("Kyle Katarn")), "the console log is read (bot join lines seen)");

if (sys != null)
{
    string? sv = await rcon.SendAsync(pw, "g_jka_jk2_102sabersystem");
    Check(sv != null && sv.Contains("\"1\""), "the chosen saber system is on in the game: " + sv?.Split('\n')[0].Trim());
    Check(proc.Snapshot().Any(l => l.Text.Contains("jka_jk2_1.02")), "the game confirms the jka_jk2_1.02 profile in its console");
}

// a second server at the same time, on its own port and home folder
var s2 = AppStorageCopy(s);
s2.Id = Guid.NewGuid().ToString("N"); s2.Name = "LiveCheck 2"; s2.MapCycle = null; s2.StartMap = "mp/duel1"; s2.BotListFile = null;
s2.Port = Enumerable.Range(s.Port + 1, 100).First(PortChecker.IsUdpPortFree);
string home2 = Path.Combine(work, "server_home2");
var plan2 = ServerConfigBuilder.Plan(s2, inst, cat, n => n == "rconpassword" ? pw : null, maps, home2);
Directory.CreateDirectory(Path.GetDirectoryName(plan2.Path)!);
File.WriteAllText(plan2.Path, plan2.Document.ToString());
using var proc2 = new ServerProcess();
proc2.Start(inst.DedicatedExe, ServerConfigBuilder.LaunchArguments(s2, inst, home2), Path.GetDirectoryName(inst.DedicatedExe)!, Path.Combine(work, "server2.log"), ServerConfigBuilder.ConsoleLogPath(inst, home2), s2.Port);
for (int i = 0; i < 300 && proc2.State == ServerState.Starting; i++) await Task.Delay(100);
Check(proc2.State == ServerState.Running && proc2.CurrentMap == "mp/duel1" && proc.State == ServerState.Running && proc.CurrentMap == "mp/ffa3",
    $"two servers run at once (ports {s.Port} and {s2.Port}: {proc.CurrentMap}, {proc2.CurrentMap})");
await proc2.StopAsync(async () => { await new RconClient("127.0.0.1", s2.Port).SendAsync(pw, "quit", TimeSpan.FromSeconds(1)); return true; });
Check(proc2.State == ServerState.Stopped && proc.State == ServerState.Running, "stopping the second leaves the first running");

// 6. stop
await proc.StopAsync(async () => { await rcon.SendAsync(pw, "quit", TimeSpan.FromSeconds(1)); return true; });
Check(proc.State == ServerState.Stopped, $"server stopped cleanly (state {proc.State}, exit {proc.ExitCode})");
string log = File.ReadAllText(Path.Combine(work, "server.log"));
Check(!log.Contains(pw), "the rcon password never appears in the log");
Check(log.Contains("mp/ffa3"), "the log has the console text");
Check(!Directory.EnumerateFiles(Path.GetDirectoryName(inst.DedicatedExe)!, "jasf_livecheck*", SearchOption.AllDirectories).Any(), "nothing was written into the game folder");
Console.WriteLine(fails == 0 ? "ALL PASSED" : $"{fails} FAILED");

static ServerInstance AppStorageCopy(ServerInstance x) =>
    System.Text.Json.JsonSerializer.Deserialize<ServerInstance>(System.Text.Json.JsonSerializer.Serialize(x))!;
return fails == 0 ? 0 : 1;
