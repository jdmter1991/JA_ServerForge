using System.Text.Json;

namespace JA_ServerForge.Configuration;

public sealed record BackupEntry(string Id, string OriginalPath, string BackupPath, DateTime CreatedUtc, string Reason);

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
            if (!File.Exists(IndexPath)) return [];
            try { return JsonSerializer.Deserialize<List<BackupEntry>>(File.ReadAllText(IndexPath)) ?? []; }
            catch (JsonException) { return []; }
        }
    }

    /// <summary>Backs up <paramref name="path"/> if it exists. Returns null when there was nothing to back up.</summary>
    public BackupEntry? Backup(string path, string reason)
    {
        if (!File.Exists(path)) return null;
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            string id = now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6];
            string dir = Path.Combine(_root, id);
            Directory.CreateDirectory(dir);
            string dest = Path.Combine(dir, Path.GetFileName(path));
            File.Copy(path, dest, overwrite: false);
            var entry = new BackupEntry(id, Path.GetFullPath(path), dest, now, reason);
            var list = List().ToList();
            list.Add(entry);
            Directory.CreateDirectory(_root);
            File.WriteAllText(IndexPath, JsonSerializer.Serialize(list, Json));
            return entry;
        }
    }

    /// <summary>Puts a backup back in place. The current file is backed up first, so a restore can be undone.</summary>
    public void Restore(BackupEntry entry)
    {
        if (!File.Exists(entry.BackupPath)) throw new FileNotFoundException("The backup copy is missing.", entry.BackupPath);
        Backup(entry.OriginalPath, $"Before restoring backup {entry.Id}");
        Directory.CreateDirectory(Path.GetDirectoryName(entry.OriginalPath)!);
        File.Copy(entry.BackupPath, entry.OriginalPath, overwrite: true);
    }

    /// <summary>Writes text to a file, backing up the old version first. Writes go to a temporary file that
    /// replaces the target, so a crash can't leave a half-written cfg.</summary>
    public BackupEntry? SafeWrite(string path, string content, string reason)
    {
        var entry = Backup(path, reason);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".jasf-tmp";
        File.WriteAllText(tmp, content, new System.Text.UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
        return entry;
    }
}
