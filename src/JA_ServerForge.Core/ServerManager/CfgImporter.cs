using JA_ServerForge.Configuration;
using JA_ServerForge.MapManager;

namespace JA_ServerForge.ServerManager;

/// <summary>Reads an existing server cfg into a server's settings. Nothing in the file is run.</summary>
public static class CfgImporter
{
    public sealed record Result(int Settings, bool Rotation, string? BotList, int SecretsFound);

    /// <param name="isKnownCvar">Tells cvars from commands for lines without set/seta.</param>
    /// <param name="setSecret">Receives passwords; null drops them.</param>
    public static Result Apply(CfgDocument doc, ServerInstance s, Func<string, bool> isKnownCvar, Action<string, string>? setSecret)
    {
        var cycle = MapCycle.Import(doc);
        int n = 0, secrets = 0;
        foreach (var (name, value) in doc.EffectiveValues(isKnownCvar))
        {
            if (name.Equals("dedicated", StringComparison.OrdinalIgnoreCase)) { s.Mode = value == "2" ? HostingMode.Internet : HostingMode.Lan; continue; }
            if (ServerInstance.IsSecret(name)) { if (value.Length > 0) { secrets++; setSecret?.Invoke(name, value); } continue; }
            if (cycle != null && cycle.Prefix.Length > 0 && name.StartsWith(cycle.Prefix, StringComparison.OrdinalIgnoreCase) && name[cycle.Prefix.Length..].All(char.IsDigit)) continue;
            if (name.Equals("nextmap", StringComparison.OrdinalIgnoreCase)) continue;
            s.Cvars[name] = value; n++;
        }
        if (cycle != null) s.MapCycle = cycle;
        var exec = doc.Commands(isKnownCvar).FirstOrDefault(c => c.Verb.Equals("exec", StringComparison.OrdinalIgnoreCase) && c.Tokens.Count > 1 && c.Tokens[1].StartsWith("bots", StringComparison.OrdinalIgnoreCase));
        if (exec != null) s.BotListFile = exec.Tokens[1];
        var map = doc.Commands(isKnownCvar).LastOrDefault(c => c.Verb.Equals("map", StringComparison.OrdinalIgnoreCase) && c.Tokens.Count > 1);
        if (map != null) s.StartMap = map.Tokens[1];
        return new Result(n, cycle != null, exec?.Tokens[1], secrets);
    }
}
