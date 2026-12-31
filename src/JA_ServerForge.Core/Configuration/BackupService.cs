using System.Text.Json;

namespace JA_ServerForge.Configuration;

public sealed record BackupEntry(string Id, string OriginalPath, string BackupPath, DateTime CreatedUtc, string Reason, string? ServerId = null);

/// <summary>
/// Copies a file into the program's own backup folder before it is changed, and can put it back.
/// Every backup is listed in index.json next to the copies.
/// </summary>
public sealed class BackupService(string backupRoot)
{
    private readonly string _root = backupRoot;
    private string IndexPath => Path.Combine(_root, "index.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly object _lock = new();

    public IReadOnlyList<BackupEntry> List()
    {
        lock (_lock)
        {
            try { return ReadIndex(); }
            catch (IOException) { return []; }
        }
    }

    private List<BackupEntry> ReadIndex()
    {
        if (!File.Exists(IndexPath)) return [];
        try { return JsonSerializer.Deserialize<List<BackupEntry>>(File.ReadAllText(IndexPath)) ?? throw new JsonException(); }
        catch (JsonException ex) { throw new IOException("Cannot update the backup index.", ex); }
    }

    private void WriteIndex(List<BackupEntry> entries)
    {
        var temp = IndexPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(entries, Json));
            File.Move(temp, IndexPath, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    /// <summary>Backs up <paramref name="path"/> if it exists. Returns null when there was nothing to back up.</summary>
    public BackupEntry? Backup(string path, string reason) => CreateBackup(path, reason, null);

    private BackupEntry? CreateBackup(string path, string reason, string? serverId)
    {
        if (!File.Exists(path)) return null;
        lock (_lock)
        {
            var list = ReadIndex();
            var now = DateTime.UtcNow;
            string id = now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6];
            string dir = Path.Combine(_root, id);
            Directory.CreateDirectory(dir);
            string dest = Path.Combine(dir, Path.GetFileName(path));
            File.Copy(path, dest, overwrite: false);
            var entry = new BackupEntry(id, Path.GetFullPath(path), dest, now, reason, serverId);
            list.Add(entry);
            WriteIndex(list);
            return entry;
        }
    }

    /// <summary>Puts a backup back in place. The current file is backed up first, so a restore can be undone.</summary>
    public void Restore(BackupEntry entry, string? serverId = null)
    {
        lock (_lock)
        {
            if (!File.Exists(entry.BackupPath)) throw new FileNotFoundException("The backup copy is missing.", entry.BackupPath);
            Replace(entry.OriginalPath, File.ReadAllBytes(entry.BackupPath), $"Before restoring backup {entry.Id}",
                entry.ServerId ?? serverId);
        }
    }

    /// <summary>Writes text to a file, backing up the old version first. Writes go to a temporary file that
    /// replaces the target, so a crash can't leave a half-written cfg.</summary>
    public BackupEntry? SafeWrite(string path, string content, string reason, string? serverId = null)
    {
        lock (_lock) return Replace(path, System.Text.Encoding.UTF8.GetBytes(content), reason, serverId);
    }

    private BackupEntry? Replace(string path, byte[] content, string reason, string? serverId)
    {
        // Saving unchanged text must not evict the last useful rollback.
        if (serverId != null && File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(content))
            return null;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".jasf-tmp";
        BackupEntry? entry;
        try
        {
            File.WriteAllBytes(tmp, content);
            entry = CreateBackup(path, reason, serverId);
            File.Move(tmp, path, overwrite: true);
        }
        finally { File.Delete(tmp); }

        // The source of a restore must stay available until the replacement succeeds.
        if (entry?.ServerId != null) KeepLatest(entry);
        return entry;
    }

    private void KeepLatest(BackupEntry latest)
    {
        var entries = ReadIndex();
        if (!entries.Contains(latest) || !File.Exists(latest.BackupPath)) return;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var retired = entries.Where(old => old.Id != latest.Id &&
            (old.ServerId == latest.ServerId ||
             (old.ServerId == null && latest.OriginalPath.Equals(old.OriginalPath, comparison))) &&
            OwnsBackup(old)).ToList();
        if (retired.Count == 0) return;

        entries.RemoveAll(retired.Contains);
        WriteIndex(entries);
        foreach (var old in retired)
        {
            File.Delete(old.BackupPath);
            string dir = Path.Combine(_root, old.Id);
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
    }

    private bool OwnsBackup(BackupEntry entry)
    {
        // An edited index must never redirect cleanup outside a generated backup directory.
        if (!System.Text.RegularExpressions.Regex.IsMatch(entry.Id, @"\A[0-9]{8}-[0-9]{6}-[0-9]{3}-[0-9a-f]{6}\z"))
            return false;
        string dir = Path.Combine(_root, entry.Id);
        string name = Path.GetFileName(entry.OriginalPath);
        return name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase)
            && entry.BackupPath == Path.Combine(dir, name)
            && new DirectoryInfo(dir).LinkTarget == null
            && new FileInfo(entry.BackupPath).LinkTarget == null;
    }
}
