using System.Diagnostics;
using JA_ServerForge.Configuration;

namespace JA_ServerForge.ServerManager;

public enum ServerState { Stopped, Starting, Running, Stopping, Crashed, FailedToStart }

public sealed record ConsoleLine(DateTime Time, string Text, bool IsError);

/// <summary>
/// One running dedicated server. It is started with an argument list (no shell), its console output is read as
/// it arrives (OpenJK's Windows console prints to stderr, see shared/sys/con_win32.cpp), and it only counts as
/// running once the engine has printed that the map loaded.
/// </summary>
public sealed class ServerProcess : IDisposable
{
    public const int MaxLines = 20000;
    private Process? _process;
    private readonly object _lock = new();
    private readonly List<ConsoleLine> _lines = [];
    private StreamWriter? _log;

    public ServerState State { get; private set; } = ServerState.Stopped;
    public int? Pid => _process is { HasExited: false } p ? p.Id : null;
    public DateTime? StartedUtc { get; private set; }
    public TimeSpan Uptime => StartedUtc is DateTime s && State is ServerState.Running or ServerState.Starting ? DateTime.UtcNow - s : TimeSpan.Zero;
    public int? ExitCode { get; private set; }
    public string? CurrentMap { get; private set; }
    public string? LastError { get; private set; }
    public string? LogFile { get; private set; }
    public int? Players { get; private set; }
    public int? Bots { get; private set; }
    private CancellationTokenSource? _watch;
    private int? _queryPort;
    private string? _statusMarker;
    private bool _awaitingMap;
    private static readonly System.Text.RegularExpressions.Regex StatusMap = new(
        @"^(?:\d{4}-\d\d-\d\d \d\d:\d\d:\d\d )?map\s*:\s*([\w./-]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public event Action<ConsoleLine>? LineReceived;
    public event Action<ServerState>? StateChanged;

    public IReadOnlyList<ConsoleLine> Snapshot() { lock (_lock) return _lines.ToList(); }

    /// <summary>Strings to hide from the console view and log (passwords that might be echoed).</summary>
    public List<string> Redactions { get; } = [];

    /// <summary>
    /// Starts the server. <paramref name="consoleLog"/> is the engine's own qconsole.log (written with
    /// "logfile 2"); on Windows the dedicated server writes its console to its own window, not to a pipe, so this
    /// file is how its output is read. <paramref name="queryPort"/> is polled with "getstatus" to know when the
    /// server is really up and which map it is on.
    /// </summary>
    public void Start(string exe, IEnumerable<string> args, string workingDirectory, string? logFile, string? consoleLog = null, int? queryPort = null, bool interactive = false)
    {
        if (State is ServerState.Starting or ServerState.Running or ServerState.Stopping)
            throw new InvalidOperationException("The server is already running.");
        // The Windows engine reads real console input events. Redirecting even one
        // stream replaces its startup handles. Background probes still use pipes.
        bool native = interactive && OperatingSystem.IsWindows();
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = !native,
            RedirectStandardError = !native,
            RedirectStandardInput = !OperatingSystem.IsWindows(),
            CreateNoWindow = !native,
            WindowStyle = native ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        // A fresh local status reply also works when the firewall blocks UDP
        // queries. Don't mistake initialization lines or a previous log for a map.
        _awaitingMap = false;
        _statusMarker = interactive && (!native || consoleLog != null) ? $"jasf_{Guid.NewGuid():N}" : null;
        if (_statusMarker != null)
            foreach (var a in new[] { "+echo", _statusMarker, "+status" }) psi.ArgumentList.Add(a);
        lock (_lock) _lines.Clear();
        ExitCode = null; CurrentMap = null; LastError = null; Players = null; Bots = null;
        _queryPort = queryPort;
        if (logFile != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
            _log = new StreamWriter(logFile, append: true) { AutoFlush = true };
            LogFile = logFile;
        }
        SetState(ServerState.Starting);
        Add($"Starting {Path.GetFileName(exe)} in {workingDirectory}", false);
        try
        {
            var p = new Process { StartInfo = psi };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) OnOutput(e.Data, false); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) OnOutput(e.Data, false); };
            p.Exited += (_, _) => { if (_process == p) OnExited(); };
            if (!p.Start()) throw new InvalidOperationException("The process didn't start.");
            _process = p;
            StartedUtc = DateTime.UtcNow;
            if (!native)
            {
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
            }
            _watch = new CancellationTokenSource();
            if (consoleLog != null) _ = TailAsync(consoleLog, _watch.Token);
            if (queryPort is int port) _ = PollAsync(port, _watch.Token);
            p.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            LastError = ex.Message;
            Add("Couldn't start the server: " + ex.Message, true);
            SetState(ServerState.FailedToStart);
            CloseLog();
        }
    }

    private async Task TailAsync(string path, CancellationToken ct)
    {
        // the engine creates (truncates) the log when it opens it; wait for a fresh file
        long pos = 0;
        DateTime started = DateTime.UtcNow;
        var pending = new System.Text.StringBuilder();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (File.Exists(path) && File.GetLastWriteTimeUtc(path) >= started.AddSeconds(-2))
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (fs.Length < pos) pos = 0;
                    fs.Seek(pos, SeekOrigin.Begin);
                    var buf = new byte[fs.Length - pos];
                    int n = await fs.ReadAsync(buf, ct);
                    pos += n;
                    pending.Append(System.Text.Encoding.Latin1.GetString(buf, 0, n));
                    string text = pending.ToString();
                    int nl;
                    while ((nl = text.IndexOf('\n')) >= 0)
                    {
                        OnOutput(text[..nl].TrimEnd('\r'), false);
                        text = text[(nl + 1)..];
                    }
                    pending.Clear().Append(text);
                }
            }
            catch (IOException) { }
            catch (OperationCanceledException) { break; }
            try { await Task.Delay(250, ct); } catch (OperationCanceledException) { break; }
        }
    }

    private async Task PollAsync(int port, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var st = await ServerQuery.GetStatusAsync("127.0.0.1", port, TimeSpan.FromMilliseconds(800), ct);
            if (st != null && !string.IsNullOrWhiteSpace(st.Map) && !ct.IsCancellationRequested)
            {
                if (st.Map != null && !string.Equals(st.Map, CurrentMap, StringComparison.OrdinalIgnoreCase))
                {
                    CurrentMap = st.Map;
                    Add($"Map: {st.Map}", false);
                }
                Players = st.Players.Count(p => p.ping > 0);
                Bots = st.Players.Count(p => p.ping == 0);
                if (State == ServerState.Starting) { SetState(ServerState.Running); Add("The server answers status queries: it is up.", false); }
            }
            try { await Task.Delay(State == ServerState.Starting ? 500 : 3000, ct); } catch (OperationCanceledException) { break; }
        }
    }

    private void OnOutput(string raw, bool isError)
    {
        string text = CfgSyntax.StripColors(raw);
        foreach (var r in Redactions) if (r.Length > 0) text = text.Replace(r, "********");
        bool err = isError || text.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || text.StartsWith("WARNING", StringComparison.OrdinalIgnoreCase);
        // "------ Server Initialization ------" then "Server: <map>" (codemp/server/sv_init.cpp, SV_SpawnServer)
        if (text.StartsWith("Server: ", StringComparison.Ordinal)) CurrentMap = text[8..].Trim();
        if (State == ServerState.Starting && _statusMarker != null)
        {
            if (text.EndsWith(_statusMarker, StringComparison.Ordinal)) _awaitingMap = true;
            else if (_awaitingMap && StatusMap.Match(text) is { Success: true } match)
            {
                CurrentMap = match.Groups[1].Value;
                SetState(ServerState.Running);
            }
        }
        // without a status query port, fall back to the engine's console lines
        if (State == ServerState.Starting && _queryPort == null && _statusMarker == null && (text.StartsWith("Server: ") || text.Contains("Game Initialization")))
            SetState(ServerState.Running);
        if (text.Contains("Couldn't load", StringComparison.OrdinalIgnoreCase) || text.Contains("Can't find map", StringComparison.OrdinalIgnoreCase) || text.Contains("couldn't exec", StringComparison.OrdinalIgnoreCase))
        {
            LastError = text;
            err = true;
        }
        Add(text, err);
    }

    private void Add(string text, bool err)
    {
        var line = new ConsoleLine(DateTime.Now, text, err);
        lock (_lock)
        {
            _lines.Add(line);
            if (_lines.Count > MaxLines) _lines.RemoveRange(0, _lines.Count - MaxLines);
        }
        try { _log?.WriteLine($"[{line.Time:yyyy-MM-dd HH:mm:ss}] {text}"); } catch (ObjectDisposedException) { }
        LineReceived?.Invoke(line);
    }

    private void OnExited()
    {
        int code = 0;
        try { code = _process?.ExitCode ?? 0; } catch (InvalidOperationException) { }
        ExitCode = code;
        _watch?.Cancel();
        bool expected = State == ServerState.Stopping;
        Add($"The server process ended (exit code {code}).", !expected && code != 0);
        SetState(expected ? ServerState.Stopped : State == ServerState.Starting ? ServerState.FailedToStart : code == 0 ? ServerState.Stopped : ServerState.Crashed);
        if (!expected && State == ServerState.FailedToStart) LastError ??= "The server stopped before it finished loading. See the console for the reason.";
        CloseLog();
    }

    private void SetState(ServerState s)
    {
        State = s;
        StateChanged?.Invoke(s);
    }

    public bool TrySendLocal(string command)
    {
        if (_process is not { HasExited: false } p || command.Any(char.IsControl)) return false;
        if (OperatingSystem.IsWindows())
            return !p.StartInfo.CreateNoWindow && WindowsServerConsole.Send(p, command);
        return TrySendStdin(command);
    }

    /// <summary>Sends a console command over stdin (Linux and macOS terminals read it; the Windows console
    /// uses input events through TrySendLocal).</summary>
    public bool TrySendStdin(string command)
    {
        if (_process is not { HasExited: false } p || !p.StartInfo.RedirectStandardInput) return false;
        if (command.Contains('\n') || command.Contains('\r')) return false;
        p.StandardInput.WriteLine(command);
        p.StandardInput.Flush();
        return true;
    }

    /// <summary>Stops the server: asks it to quit (through <paramref name="quit"/>, e.g. RCON), waits, then ends the process.</summary>
    public async Task StopAsync(Func<Task<bool>>? quit = null, TimeSpan? wait = null)
    {
        var p = _process;
        if (p == null || p.HasExited) { SetState(ServerState.Stopped); return; }
        SetState(ServerState.Stopping);
        bool asked = false;
        if (!p.StartInfo.CreateNoWindow) asked = TrySendLocal("quit");
        if (!asked && quit != null) { try { asked = await quit(); } catch (Exception ex) { Add("Couldn't ask the server to quit: " + ex.Message, true); } }
        if (!asked) asked = TrySendStdin("quit");
        if (asked)
        {
            using var cts = new CancellationTokenSource(wait ?? TimeSpan.FromSeconds(8));
            try { await p.WaitForExitAsync(cts.Token); } catch (OperationCanceledException) { }
        }
        if (!p.HasExited)
        {
            Add("Ending the server process.", false);
            try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            await p.WaitForExitAsync();
        }
    }

    private void CloseLog()
    {
        try { _log?.Dispose(); } catch (ObjectDisposedException) { }
        _log = null;
    }

    public void Dispose()
    {
        try { if (_process is { HasExited: false } p) p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        _process?.Dispose();
        CloseLog();
    }
}
