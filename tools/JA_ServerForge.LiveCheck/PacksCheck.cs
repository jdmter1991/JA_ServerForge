using JA_ServerForge.GameAdapters;
using JA_ServerForge.MapManager;
using JA_ServerForge.Metadata;
using JA_ServerForge.ServerManager;

/// <summary>
/// Starts a real dedicated server for every preset that needs the packs of other games, for every choice of the sections
/// "ROTS saber fighting" and "SWTOR Force powers", and once with every setting of both sections away from its default:
///   LiveCheck WORK GAME MOD EXE packs [seconds per server] [part of a name]
/// Every server is made by the same code as in the program, runs on the LAN from a home folder of its own, and is read over RCON.
/// </summary>
static class PacksCheck
{
    sealed record Case(string Name, ServerInstance Server, Dictionary<string, string> Want);

    public static async Task<int> Run(string work, GameInstallation inst, int seconds, string filter)
    {
        var cat = GameCatalog.Build(inst);
        var rules = RuleLibrary.Load(cat);
        var file = ServerPresetLibrary.Load();
        var maps = MapScanner.Scan(new JA_ServerForge.Assets.GameFileSystem(inst.SearchFolders)).Maps.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cases = new List<Case>();
        void Add(string name, ServerInstance s) => cases.Add(new(name, s, s.Cvars.Where(c => c.Key.StartsWith("g_rots") || c.Key.StartsWith("g_expanded")).ToDictionary()));
        ServerInstance Make(string id) => ServerPresetLibrary.Create(file.Presets.First(p => p.Id == id), file, inst, cat, rules);

        foreach (var p in file.Presets.Where(p => p.Needs.Count > 0)) Add("preset " + p.Id, Make(p.Id));
        const string both = "nicjk_rots_swtor_ffa";
        foreach (var r in rules.Category("rots")!.Modules)
            foreach (var w in rules.Category("swtor")!.Modules)
            {
                var s = Make(both);
                RuleLibrary.Apply(s, rules.Category("rots")!, r);
                RuleLibrary.Apply(s, rules.Category("swtor")!, w);
                Add($"choice rots={r.Id} swtor={w.Id}", s);
            }
        var all = Make(both);
        foreach (var c in cat.AvailableCvars.Where(c => (c.Name.StartsWith("g_rots") || c.Name.StartsWith("g_expandedforcepowers")) && !c.IsReadOnly))
        {
            string d = c.Default ?? "0";
            if (double.TryParse(d, System.Globalization.CultureInfo.InvariantCulture, out var v))
                all.Cvars[c.Name] = c.Name is "g_rotsCombat" or "g_expandedforcepowers" ? "1" : v == 0 ? "1" : v == 1 ? "0" : (v * 0.5).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        Add("every setting changed", all);
        cases = cases.Where(c => c.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        int fails = 0, number = 0;
        var gate = new SemaphoreSlim(2);
        await Task.WhenAll(cases.Select(async c =>
        {
            int n = Interlocked.Increment(ref number);
            await gate.WaitAsync();
            try
            {
                var problems = await One(Path.Combine(work, "s" + n), inst, cat, maps, c, seconds, 29200 + n * 2);
                lock (gate)
                {
                    if (problems.bad.Count > 0) fails++;
                    Console.WriteLine($"{(problems.bad.Count == 0 ? "PASS" : "FAIL")}  {c.Name}: {problems.text}{string.Concat(problems.bad.Select(b => "\n        " + b))}");
                }
            }
            catch (Exception e) { lock (gate) { fails++; Console.WriteLine($"FAIL  {c.Name}: {e.Message}"); } }
            finally { gate.Release(); }
        }));
        Console.WriteLine(fails == 0 ? $"ALL {cases.Count} PASSED" : $"{fails} of {cases.Count} FAILED");
        return fails == 0 ? 0 : 1;
    }

    static async Task<(string text, List<string> bad)> One(string work, GameInstallation inst, GameCatalog cat, HashSet<string> maps, Case c, int seconds, int port)
    {
        var bad = new List<string>();
        var s = c.Server;
        s.Mode = HostingMode.Lan;
        s.ConfigFolder = "home";
        s.IsolatedHome = true;
        s.UseRcon = true;
        s.Port = port;
        string pw = "lc" + Guid.NewGuid().ToString("N")[..10], home = Path.Combine(work, "home");
        var plan = ServerConfigBuilder.Plan(s, inst, cat, n => n == "rconpassword" ? pw : null, maps, home);
        bad.AddRange(plan.Errors.Select(e => "cfg: " + e));
        Directory.CreateDirectory(Path.GetDirectoryName(plan.Path)!);
        File.WriteAllText(plan.Path, plan.Document.ToString());
        using var proc = new ServerProcess();
        proc.Redactions.Add(pw);
        string log = Path.Combine(work, "server.log");
        proc.Start(inst.DedicatedExe, ServerConfigBuilder.LaunchArguments(s, inst, home), Path.GetDirectoryName(inst.DedicatedExe)!, log, ServerConfigBuilder.ConsoleLogPath(inst, home), s.Port);
        for (int i = 0; i < 600 && proc.State == ServerState.Starting; i++) await Task.Delay(100);
        if (proc.State != ServerState.Running) { bad.Add("not running: " + proc.State); return ("", bad); }
        await Task.Delay(seconds * 1000);
        var rcon = new RconClient("127.0.0.1", s.Port);
        foreach (var (name, value) in c.Want)
        {
            string? answer = await rcon.SendAsync(pw, name);
            if (answer == null || !System.Text.RegularExpressions.Regex.Replace(answer, @"\^\d", "").Contains($"\"{value}\"")) bad.Add($"{name} should be {value}: {answer?.Trim()}");
        }
        string groups = "";
        for (int i = 0; i < 5; i++) { await Task.Delay(1000); groups += await rcon.SendAsync(pw, "rots groups") + "\n"; }
        string map = proc.CurrentMap ?? "";
        if (proc.State != ServerState.Running) bad.Add("the server ended by itself");
        await proc.StopAsync(async () => { await rcon.SendAsync(pw, "quit", TimeSpan.FromSeconds(1)); return true; });
        File.WriteAllText(Path.Combine(work, "groups.txt"), groups);
        var lines = File.ReadAllLines(log);
        int kills = lines.Count(l => l.Contains("Kill:")), bots = lines.Where(l => l.Contains("ClientConnect:") && l.Contains("(BOT)")).Select(l => l[l.IndexOf("ClientConnect:")..]).Distinct().Count(), pairs = groups.Split('\n').Count(l => l.Contains(" attacks "));
        string powers = lines.FirstOrDefault(l => l.Contains("expanded Force powers (")) ?? "";
        bool on = c.Want.GetValueOrDefault("g_expandedforcepowers") == "1";
        if (on && !powers.Contains($"mode {c.Want.GetValueOrDefault("g_expandedforcepowers_mode")}")) bad.Add("the powers were not read in this mode: " + powers);
        if (bots == 0) bad.Add("no bot is there");
        if (s.BotListFile?.Contains("rots") == true && pairs > 0 != (c.Want.GetValueOrDefault("g_rotsCombat") == "1")) bad.Add($"{pairs} fights by the ROTS rules were seen");
        foreach (var l in lines.Where(l => l.Contains("ERROR", StringComparison.OrdinalIgnoreCase) && !l.Contains("0 errors")).Distinct().Take(4)) bad.Add("log: " + l);
        return ($"{map}, {bots} bots, {kills} kills, {pairs} ROTS fights seen; {powers.Trim()}", bad);
    }
}
