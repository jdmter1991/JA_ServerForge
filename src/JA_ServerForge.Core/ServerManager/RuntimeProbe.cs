using System.Diagnostics;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;

namespace JA_ServerForge.ServerManager;

/// <summary>
/// Runtime option discovery: starts the selected dedicated server once, briefly and in isolation, to have it
/// print its own cvar and command lists. It runs only when the user asks for it, in LAN mode (dedicated 1, so
/// it never registers with a master server), on a free port, with its own temporary fs_homepath (so it writes
/// nothing into the game folder), loads one map so the game module registers its cvars, and quits.
/// </summary>
public static class RuntimeProbe
{
    public sealed record ProbeResult(bool Success, string OutputPath, int CvarCount, int CommandCount, string Message);

    public static async Task<ProbeResult> RunAsync(GameInstallation inst, string map, string outputPath, string scratchHome, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (!File.Exists(inst.DedicatedExe)) return new(false, outputPath, 0, 0, "The dedicated server executable doesn't exist.");
        int port = Enumerable.Range(29170, 200).FirstOrDefault(PortChecker.IsUdpPortFree);
        if (port == 0) return new(false, outputPath, 0, 0, "No free UDP port was found between 29170 and 29369.");
        Directory.CreateDirectory(scratchHome);
        var args = new List<string> { "+set", "dedicated", "1", "+set", "net_port", port.ToString(), "+set", "fs_homepath", scratchHome, "+set", "sv_maxclients", "2", "+set", "logfile", "2", "+set", "com_timestamps", "0" };
        if (!string.IsNullOrEmpty(inst.ModDir) && !inst.ModDir.Equals(inst.BaseDir, StringComparison.OrdinalIgnoreCase)) args.AddRange(["+set", "fs_game", inst.ModDir]);
        args.AddRange(["+map", map, "+cvarlist", "+cmdlist", "+quit"]);
        var psi = new ProcessStartInfo
        {
            FileName = inst.DedicatedExe, WorkingDirectory = Path.GetDirectoryName(inst.DedicatedExe)!, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        progress?.Report($"Starting {Path.GetFileName(inst.DedicatedExe)} on LAN port {port} with a temporary home folder...");
        var lines = new List<string>();
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (lines) lines.Add(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (lines) lines.Add(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        try { await p.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            progress?.Report("The server didn't quit in time and was stopped.");
        }
        p.WaitForExit(2000);
        List<string> copy;
        lock (lines) copy = lines.ToList();
        // the Windows dedicated server writes its console to its own window; its qconsole.log has the same text
        string log = Path.Combine(scratchHome, string.IsNullOrEmpty(inst.ModDir) ? inst.BaseDir : inst.ModDir, "qconsole.log");
        if (File.Exists(log)) copy.AddRange(await File.ReadAllLinesAsync(log, System.Text.Encoding.Latin1, CancellationToken.None));
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        await File.WriteAllLinesAsync(outputPath, copy, CancellationToken.None);
        var parsed = RuntimeCvarList.Parse(copy, Path.GetFileName(outputPath));
        if (parsed.Cvars.Count == 0)
            return new(false, outputPath, 0, 0, "The server printed no cvar list. Check the saved output for an error (for example a missing map).");
        bool gameLoaded = copy.Any(l => l.Contains("Game Initialization", StringComparison.OrdinalIgnoreCase));
        string msg = $"Found {parsed.Cvars.Count} cvars and {parsed.Commands.Count} commands." + (gameLoaded ? "" : " The map didn't load, so the game module's own options may be missing.");
        return new(true, outputPath, parsed.Cvars.Count, parsed.Commands.Count, msg);
    }
}
