using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using JA_ServerForge.Configuration;

namespace JA_ServerForge.ServerManager;

public static class PortChecker
{
    /// <summary>True when nothing on this computer has the UDP port open.</summary>
    public static bool IsUdpPortFree(int port)
    {
        try
        {
            var used = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners();
            return used.All(ep => ep.Port != port);
        }
        catch (NetworkInformationException)
        {
            try { using var u = new UdpClient(port); return true; }
            catch (SocketException) { return false; }
        }
    }

    public static List<IPAddress> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .ToList();

    public static bool IsValidPort(int port) => port is >= 1024 and <= 65535;
}

/// <summary>
/// The id Tech 3 remote console: one UDP packet "\xff\xff\xff\xffrcon &lt;password&gt; &lt;command&gt;", answered by
/// "\xff\xff\xff\xffprint\n..." packets. The password is never logged.
/// </summary>
public sealed class RconClient(string host, int port)
{
    private static readonly Encoding Latin1 = Encoding.Latin1;

    public async Task<string?> SendAsync(string password, string command, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (CfgSyntax.ValidateValue(password) != null || password.Contains(' '))
            throw new ArgumentException("The rcon password can't contain spaces, quotes, semicolons or line breaks.");
        if (command.Contains('\n') || command.Contains('\r')) throw new ArgumentException("A command can't contain line breaks.");
        using var udp = new UdpClient();
        udp.Connect(host, port);
        var payload = new byte[] { 0xff, 0xff, 0xff, 0xff }.Concat(Latin1.GetBytes($"rcon {password} {command}")).ToArray();
        await udp.SendAsync(payload, ct);
        var sb = new StringBuilder();
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(2));
        bool any = false;
        while (DateTime.UtcNow < deadline)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(any ? TimeSpan.FromMilliseconds(250) : deadline - DateTime.UtcNow);
            try
            {
                var r = await udp.ReceiveAsync(cts.Token);
                string text = Latin1.GetString(r.Buffer);
                if (text.StartsWith("\xff\xff\xff\xffprint\n")) text = text[10..];
                else if (text.StartsWith("\xff\xff\xff\xff")) text = text[4..];
                sb.Append(text);
                any = true;
            }
            catch (OperationCanceledException) { break; }
            catch (SocketException) { break; }
        }
        return any ? CfgSyntax.StripColors(sb.ToString()) : null;
    }
}

/// <summary>A server's answer to the standard "getstatus" query.</summary>
public sealed record ServerStatus(Dictionary<string, string> Info, List<(int score, int ping, string name)> Players)
{
    public string? Map => Info.GetValueOrDefault("mapname");
    public string? HostName => Info.GetValueOrDefault("sv_hostname");
}

/// <summary>
/// The id Tech 3 status query every Jedi Academy server answers without a password
/// ("\xff\xff\xff\xffgetstatus", codemp/server/sv_main.cpp SVC_Status). Used to tell when a server is really up
/// and which map it runs, whatever mod it is.
/// </summary>
public static class ServerQuery
{
    public static async Task<ServerStatus?> GetStatusAsync(string host, int port, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        using var udp = new UdpClient();
        try
        {
            udp.Connect(host, port);
            await udp.SendAsync(new byte[] { 0xff, 0xff, 0xff, 0xff }.Concat(Encoding.Latin1.GetBytes("getstatus")).ToArray(), ct);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout ?? TimeSpan.FromSeconds(1));
            var r = await udp.ReceiveAsync(cts.Token);
            return Parse(Encoding.Latin1.GetString(r.Buffer));
        }
        catch (OperationCanceledException) { return null; }
        catch (SocketException) { return null; }
    }

    public static ServerStatus? Parse(string packet)
    {
        const string head = "\xff\xff\xff\xffstatusResponse";
        if (!packet.StartsWith(head)) return null;
        var lines = packet[head.Length..].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var info = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (lines.Length > 0)
        {
            var parts = lines[0].Split('\\');
            for (int i = 1; i + 1 < parts.Length; i += 2) info[parts[i]] = parts[i + 1];
        }
        var players = new List<(int, int, string)>();
        foreach (var l in lines.Skip(1))
        {
            var m = System.Text.RegularExpressions.Regex.Match(l, "^(-?\\d+) (\\d+) \"(.*)\"");
            if (m.Success) players.Add((int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), CfgSyntax.StripColors(m.Groups[3].Value)));
        }
        return new ServerStatus(info, players);
    }
}
