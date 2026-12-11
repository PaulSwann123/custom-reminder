using System.IO.Compression;
namespace CustomReminder.Services;

/// <summary>Local data backup / restore of the SQLite database.</summary>
public class BackupService
{
    private readonly DatabaseService _db;

    public BackupService(DatabaseService db) => _db = db;

    public string BackupFolder => Path.Combine(_db.DataFolder, "Backups");

    public string BackupNow()
    {
        Directory.CreateDirectory(BackupFolder);
        var file = Path.Combine(BackupFolder,
            $"customreminder-backup-{DateTime.Now:yyyyMMdd-HHmmss-fff}.crbackup");
        BackupTo(file);
        return file;
    }

    public void BackupTo(string destinationPath)
    {
        if (Path.GetExtension(destinationPath).Equals(".db", StringComparison.OrdinalIgnoreCase))
        { _db.BackupTo(destinationPath); return; }
        var snapshot = Path.Combine(_db.DataFolder, $"snapshot-{Guid.NewGuid():N}.db");
        var temporary = destinationPath + ".partial";
        try
        {
            _db.BackupTo(snapshot);
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                archive.CreateEntryFromFile(snapshot, "database.db");
                var sounds = Path.Combine(_db.DataFolder, "Sounds");
                if (Directory.Exists(sounds))
                    foreach (var sound in Directory.GetFiles(sounds).Where(p => Path.GetExtension(p).ToLowerInvariant() is ".mp3" or ".wav"))
                        archive.CreateEntryFromFile(sound, "Sounds/" + Path.GetFileName(sound));
            }
            File.Move(temporary, destinationPath, true);
        }
        finally { if (File.Exists(snapshot)) File.Delete(snapshot); if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public void BackupIfDue()
    {
        if (DateTime.TryParse(_db.GetSetting("LastAutoBackup"), out var last) && DateTime.UtcNow - last < TimeSpan.FromDays(1)) return;
        BackupNow();
        _db.SetSetting("LastAutoBackup", DateTime.UtcNow.ToString("o"));
        foreach (var old in ListBackups().Skip(14)) File.Delete(old);
    }

    /// <summary>
    /// Restores a backup. The caller must restart the app afterwards so the
    /// database connection re-opens cleanly.
    /// </summary>
    public void RestoreFrom(string backupPath)
    {
        var password = _db.GetSetting("AppLock") ?? "";
        var rollback = Path.Combine(_db.DataFolder, $"before-restore-{Guid.NewGuid():N}.db");
        var staging = Path.Combine(_db.DataFolder, $"restore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var database = backupPath;
            if (!Path.GetExtension(backupPath).Equals(".db", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(backupPath);
                if (archive.Entries.Count > 10000 || archive.Entries.Sum(e => e.Length) > 1_000_000_000)
                    throw new InvalidDataException("Backup is too large (maximum 1 GB).");
                var dbEntry = archive.GetEntry("database.db") ?? throw new InvalidDataException("Backup contains no database.");
                database = Path.Combine(staging, "database.db"); dbEntry.ExtractToFile(database);
                var soundFolder = Path.Combine(staging, "Sounds"); Directory.CreateDirectory(soundFolder);
                foreach (var entry in archive.Entries.Where(e => e.FullName.StartsWith("Sounds/", StringComparison.Ordinal)))
                {
                    if (entry.Name.Length == 0 || entry.FullName != "Sounds/" + entry.Name ||
                        Path.GetExtension(entry.Name).ToLowerInvariant() is not (".mp3" or ".wav"))
                        throw new InvalidDataException("Invalid sound entry in backup.");
                    entry.ExtractToFile(Path.Combine(soundFolder, entry.Name));
                }
            }
            DatabaseService.ValidateBackup(database);
            _db.BackupTo(rollback);
            try
            {
                _db.RestoreFrom(database);
                var sounds = Path.Combine(_db.DataFolder, "Sounds"); Directory.CreateDirectory(sounds);
                var restoredSounds = Path.Combine(staging, "Sounds");
                if (Directory.Exists(restoredSounds))
                    foreach (var source in Directory.GetFiles(restoredSounds))
                        File.Copy(source, Path.Combine(sounds, Path.GetFileName(source)), true);
                foreach (var reminder in _db.GetReminders())
                    if (!string.IsNullOrEmpty(reminder.SoundPath) && File.Exists(Path.Combine(sounds, Path.GetFileName(reminder.SoundPath))))
                    {
                        reminder.SoundPath = Path.Combine(sounds, Path.GetFileName(reminder.SoundPath));
                        _db.UpsertReminder(reminder);
                    }
                var defaultSound = _db.GetSetting("DefaultSound");
                if (!string.IsNullOrEmpty(defaultSound) && File.Exists(Path.Combine(sounds, Path.GetFileName(defaultSound))))
                    _db.SetSetting("DefaultSound", Path.Combine(sounds, Path.GetFileName(defaultSound)));
                // A backup cannot replace this installation's privacy password.
                _db.SetSetting("AppLock", password);
                _db.SetSetting("PremiumCached", "false");
            }
            catch { _db.RestoreFrom(rollback); throw; }
        }
        finally
        {
            Directory.Delete(staging, true);
            if (File.Exists(rollback)) File.Delete(rollback);
        }
    }

    public List<string> ListBackups()
    {
        if (!Directory.Exists(BackupFolder)) return new();
        return Directory.GetFiles(BackupFolder).Where(p => Path.GetExtension(p) is ".db" or ".crbackup")
            .OrderByDescending(f => f).ToList();
    }
}
