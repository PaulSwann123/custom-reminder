using CustomReminder.Models;
using Microsoft.Data.Sqlite;

namespace CustomReminder.Services;

/// <summary>
/// SQLite-backed persistence. Fully offline; the database lives under
/// %LOCALAPPDATA%\CustomReminder\customreminder.db for unpackaged runs and
/// inside the package's ApplicationData for packaged runs.
/// </summary>
public sealed partial class DatabaseService : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly object _lock = new();

    public string DatabasePath { get; }
    public string DataFolder { get; }

    public DatabaseService(string? dataFolder = null)
    {
        DataFolder = dataFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CustomReminder");
        Directory.CreateDirectory(DataFolder);
        DatabasePath = Path.Combine(DataFolder, "customreminder.db");

        _db = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = DatabasePath, Pooling = false }.ToString());
        _db.Open();
        ApplyPragmas();
        Migrate();
    }

    private void ApplyPragmas()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA synchronous=FULL; PRAGMA busy_timeout=5000;";
        cmd.ExecuteNonQuery();
    }

    private void Migrate()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Categories (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                Color TEXT NOT NULL DEFAULT '#FF0078D4'
            );
            CREATE TABLE IF NOT EXISTS Reminders (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Title TEXT NOT NULL,
                Message TEXT NOT NULL DEFAULT '',
                CategoryId INTEGER NULL REFERENCES Categories(Id) ON DELETE SET NULL,
                IsEnabled INTEGER NOT NULL DEFAULT 1,
                StartLocal TEXT NOT NULL,
                Recurrence INTEGER NOT NULL DEFAULT 0,
                Interval INTEGER NOT NULL DEFAULT 1,
                WeekDays TEXT NOT NULL DEFAULT '',
                EndLocal TEXT NULL,
                MaxOccurrences INTEGER NULL,
                FiredCount INTEGER NOT NULL DEFAULT 0,
                NextTriggerLocal TEXT NULL,
                SnoozeUntilLocal TEXT NULL,
                SoundPath TEXT NULL,
                UseTts INTEGER NOT NULL DEFAULT 0,
                TtsText TEXT NOT NULL DEFAULT '',
                VolumeOverride INTEGER NULL,
                FullScreen INTEGER NOT NULL DEFAULT 0,
                RequiresAck INTEGER NOT NULL DEFAULT 0,
                SnoozeMinutes INTEGER NOT NULL DEFAULT 10,
                AdvanceMinutes TEXT NOT NULL DEFAULT '',
                IsMedication INTEGER NOT NULL DEFAULT 0,
                MedicationName TEXT NOT NULL DEFAULT '',
                Dosage TEXT NOT NULL DEFAULT '',
                LastFiredKey TEXT NULL,
                CreatedUtc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_Reminders_Next ON Reminders(NextTriggerLocal);
            CREATE TABLE IF NOT EXISTS Logs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ReminderId INTEGER NOT NULL,
                ReminderTitle TEXT NOT NULL DEFAULT '',
                Kind TEXT NOT NULL,
                OccurrenceLocal TEXT NULL,
                LoggedUtc TEXT NOT NULL,
                Note TEXT NOT NULL DEFAULT ''
            );
            CREATE INDEX IF NOT EXISTS IX_Logs_Reminder ON Logs(ReminderId, Kind, OccurrenceLocal);
            CREATE TABLE IF NOT EXISTS MedicationLog (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ReminderId INTEGER NOT NULL,
                ReminderTitle TEXT NOT NULL DEFAULT '',
                MedicationName TEXT NOT NULL DEFAULT '',
                Dosage TEXT NOT NULL DEFAULT '',
                OccurrenceLocal TEXT NOT NULL,
                Status TEXT NOT NULL,
                LoggedUtc TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Settings (
                Key TEXT PRIMARY KEY,
                Value TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
        UpgradeSchema();
        SeedCategories();
    }

    private void SeedCategories()
    {
        using var check = _db.CreateCommand();
        check.CommandText = "SELECT COUNT(*) FROM Categories";
        if ((long)check.ExecuteScalar()! > 0) return;

        var defaults = new[]
        {
            ("General", "#FF0078D4"), ("Medication", "#FFD13438"),
            ("Work", "#FF5C2D91"), ("Personal", "#FF107C10"), ("Health", "#FF008272")
        };
        foreach (var (name, color) in defaults)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "INSERT INTO Categories(Name, Color) VALUES ($n, $c)";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$c", color);
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- Categories ----------

    public List<Category> GetCategories()
    {
        lock (_lock)
        {
            var list = new List<Category>();
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT Id, Name, Color, ParentId FROM Categories ORDER BY Name";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new Category { Id = r.GetInt32(0), Name = r.GetString(1), Color = r.GetString(2),
                    ParentId = r.IsDBNull(3) ? null : r.GetInt32(3) });
            foreach (var c in list)
                c.DisplayName = c.ParentId is int parent && list.Find(x => x.Id == parent) is Category p
                    ? $"{p.Name} / {c.Name}" : c.Name;
            return list;
        }
    }

    public int UpsertCategory(Category c)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            if (c.Id == 0)
            {
                cmd.CommandText = "INSERT INTO Categories(Name, Color, ParentId) VALUES ($n, $c, $p); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("$p", (object?)c.ParentId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$n", c.Name);
                cmd.Parameters.AddWithValue("$c", c.Color);
                return c.Id = (int)(long)cmd.ExecuteScalar()!;
            }
            cmd.CommandText = "UPDATE Categories SET Name=$n, Color=$c, ParentId=$p WHERE Id=$id";
            cmd.Parameters.AddWithValue("$p", (object?)c.ParentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$n", c.Name);
            cmd.Parameters.AddWithValue("$c", c.Color);
            cmd.Parameters.AddWithValue("$id", c.Id);
            cmd.ExecuteNonQuery();
            return c.Id;
        }
    }

    public void DeleteCategory(int id)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "DELETE FROM Categories WHERE Id=$id";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- Reminders ----------

    public List<Reminder> GetReminders()
    {
        lock (_lock)
        {
            var list = new List<Reminder>();
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                SELECT r.*, COALESCE(c.Name,'') AS CategoryName, COALESCE(c.Color,'#FF0078D4') AS CategoryColor
                FROM Reminders r LEFT JOIN Categories c ON c.Id = r.CategoryId
                ORDER BY r.NextTriggerLocal IS NULL, r.NextTriggerLocal
                """;
            using var rd = cmd.ExecuteReader();
            while (rd.Read()) list.Add(MapReminder(rd));
            return list;
        }
    }

    public List<Reminder> GetMedicationReminders()
    {
        lock (_lock)
        {
            var list = new List<Reminder>();
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                SELECT r.*, COALESCE(c.Name,'') AS CategoryName, COALESCE(c.Color,'#FF0078D4') AS CategoryColor
                FROM Reminders r LEFT JOIN Categories c ON c.Id = r.CategoryId
                WHERE r.IsMedication = 1
                ORDER BY r.NextTriggerLocal IS NULL, r.NextTriggerLocal
                """;
            using var rd = cmd.ExecuteReader();
            while (rd.Read()) list.Add(MapReminder(rd));
            return list;
        }
    }

    private static Reminder MapReminder(SqliteDataReader r)
    {
        return new Reminder
        {
            Id = r.GetInt32(0),
            Title = r.GetString(1),
            Message = r.GetString(2),
            CategoryId = r.IsDBNull(3) ? null : r.GetInt32(3),
            IsEnabled = r.GetInt32(4) == 1,
            Start = ParseLocal(r.GetString(5)),
            Recurrence = (RecurrenceType)r.GetInt32(6),
            Interval = Math.Max(1, r.GetInt32(7)),
            WeekDays = ParseWeekDays(r.GetString(8)),
            End = r.IsDBNull(9) ? null : ParseLocal(r.GetString(9)),
            MaxOccurrences = r.IsDBNull(10) ? null : r.GetInt32(10),
            FiredCount = r.GetInt32(11),
            NextTrigger = r.IsDBNull(12) ? null : ParseLocal(r.GetString(12)),
            SnoozeUntil = r.IsDBNull(13) ? null : ParseLocal(r.GetString(13)),
            SoundPath = r.IsDBNull(14) ? null : r.GetString(14),
            UseTts = r.GetInt32(15) == 1,
            TtsText = r.GetString(16),
            VolumeOverride = r.IsDBNull(17) ? null : r.GetInt32(17),
            FullScreenNotification = r.GetInt32(18) == 1,
            RequiresAcknowledgement = r.GetInt32(19) == 1,
            SnoozeMinutes = Math.Max(1, r.GetInt32(20)),
            AdvanceMinutes = ParseIntList(r.GetString(21)),
            IsMedication = r.GetInt32(22) == 1,
            MedicationName = r.GetString(23),
            Dosage = r.GetString(24),
            LastFiredKey = r.IsDBNull(25) ? null : r.GetString(25),
            CreatedUtc = DateTime.Parse(r.GetString(26), null, System.Globalization.DateTimeStyles.RoundtripKind),
            CategoryName = r.GetString(r.GetOrdinal("CategoryName")),
            CategoryColor = r.GetString(r.GetOrdinal("CategoryColor")),
            Options = System.Text.Json.JsonSerializer.Deserialize<ReminderOptions>(
                r.GetString(r.GetOrdinal("OptionsJson"))) ?? new()
        };
    }

    public int UpsertReminder(Reminder m)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            if (m.Id == 0)
            {
                cmd.CommandText = """
                    INSERT INTO Reminders (Title, Message, CategoryId, IsEnabled, StartLocal, Recurrence, Interval,
                        WeekDays, EndLocal, MaxOccurrences, FiredCount, NextTriggerLocal, SnoozeUntilLocal, SoundPath,
                        UseTts, TtsText, VolumeOverride, FullScreen, RequiresAck, SnoozeMinutes, AdvanceMinutes,
                        IsMedication, MedicationName, Dosage, LastFiredKey, CreatedUtc)
                    VALUES ($t,$msg,$cat,$en,$st,$rec,$iv,$wd,$end,$max,$fc,$nt,$su,$snd,$tts,$ttx,$vol,$fs,$ack,$snz,$adv,$med,$mn,$dose,$lfk,$created);
                    SELECT last_insert_rowid();
                    """;
                cmd.Parameters.AddWithValue("$created", m.CreatedUtc.ToString("o"));
            }
            else
            {
                cmd.CommandText = """
                    UPDATE Reminders SET Title=$t, Message=$msg, CategoryId=$cat, IsEnabled=$en, StartLocal=$st,
                        Recurrence=$rec, Interval=$iv, WeekDays=$wd, EndLocal=$end, MaxOccurrences=$max,
                        FiredCount=$fc, NextTriggerLocal=$nt, SnoozeUntilLocal=$su, SoundPath=$snd, UseTts=$tts,
                        TtsText=$ttx, VolumeOverride=$vol, FullScreen=$fs, RequiresAck=$ack, SnoozeMinutes=$snz,
                        AdvanceMinutes=$adv, IsMedication=$med, MedicationName=$mn, Dosage=$dose, LastFiredKey=$lfk
                    WHERE Id=$id
                    """;
                cmd.Parameters.AddWithValue("$id", m.Id);
            }

            cmd.Parameters.AddWithValue("$t", m.Title);
            cmd.Parameters.AddWithValue("$msg", m.Message);
            cmd.Parameters.AddWithValue("$cat", (object?)m.CategoryId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$en", m.IsEnabled ? 1 : 0);
            cmd.Parameters.AddWithValue("$st", FormatLocal(m.Start));
            cmd.Parameters.AddWithValue("$rec", (int)m.Recurrence);
            cmd.Parameters.AddWithValue("$iv", Math.Max(1, m.Interval));
            cmd.Parameters.AddWithValue("$wd", string.Join(',', m.WeekDays.Select(d => (int)d)));
            cmd.Parameters.AddWithValue("$end", m.End is DateTime e ? FormatLocal(e) : DBNull.Value);
            cmd.Parameters.AddWithValue("$max", (object?)m.MaxOccurrences ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$fc", m.FiredCount);
            cmd.Parameters.AddWithValue("$nt", m.NextTrigger is DateTime n ? FormatLocal(n) : DBNull.Value);
            cmd.Parameters.AddWithValue("$su", m.SnoozeUntil is DateTime s ? FormatLocal(s) : DBNull.Value);
            cmd.Parameters.AddWithValue("$snd", (object?)m.SoundPath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$tts", m.UseTts ? 1 : 0);
            cmd.Parameters.AddWithValue("$ttx", m.TtsText);
            cmd.Parameters.AddWithValue("$vol", (object?)m.VolumeOverride ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$fs", m.FullScreenNotification ? 1 : 0);
            cmd.Parameters.AddWithValue("$ack", m.RequiresAcknowledgement ? 1 : 0);
            cmd.Parameters.AddWithValue("$snz", Math.Max(1, m.SnoozeMinutes));
            cmd.Parameters.AddWithValue("$adv", string.Join(',', m.AdvanceMinutes));
            cmd.Parameters.AddWithValue("$med", m.IsMedication ? 1 : 0);
            cmd.Parameters.AddWithValue("$mn", m.MedicationName);
            cmd.Parameters.AddWithValue("$dose", m.Dosage);
            cmd.Parameters.AddWithValue("$lfk", (object?)m.LastFiredKey ?? DBNull.Value);

            if (m.Id == 0) m.Id = (int)(long)cmd.ExecuteScalar()!;
            else cmd.ExecuteNonQuery();
            using var options = _db.CreateCommand();
            options.CommandText = "UPDATE Reminders SET OptionsJson=$json WHERE Id=$id";
            options.Parameters.AddWithValue("$id", m.Id);
            options.Parameters.AddWithValue("$json", System.Text.Json.JsonSerializer.Serialize(m.Options));
            options.ExecuteNonQuery();
            return m.Id;
        }
    }

    /// <summary>Lightweight update of the volatile scheduling columns only.</summary>
    public void SaveScheduleState(Reminder m)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                UPDATE Reminders SET FiredCount=$fc, NextTriggerLocal=$nt, SnoozeUntilLocal=$su,
                    LastFiredKey=$lfk, IsEnabled=$en
                WHERE Id=$id
                """;
            cmd.Parameters.AddWithValue("$fc", m.FiredCount);
            cmd.Parameters.AddWithValue("$nt", m.NextTrigger is DateTime n ? FormatLocal(n) : DBNull.Value);
            cmd.Parameters.AddWithValue("$su", m.SnoozeUntil is DateTime s ? FormatLocal(s) : DBNull.Value);
            cmd.Parameters.AddWithValue("$lfk", (object?)m.LastFiredKey ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$en", m.IsEnabled ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", m.Id);
            cmd.ExecuteNonQuery();
        }
    }

    public void DeleteReminder(int id)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "DELETE FROM Reminders WHERE Id=$id";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- Logs ----------

    public void AddLog(int reminderId, string title, LogKind kind, DateTime? occurrence, string note = "")
    {
        lock (_lock)
        {
            if (kind == LogKind.Advance && occurrence is DateTime advance)
            {
                using var receipt = _db.CreateCommand();
                receipt.CommandText = "INSERT OR IGNORE INTO AdvanceReceipts VALUES($id,$occurrence,$note)";
                receipt.Parameters.AddWithValue("$id", reminderId);
                receipt.Parameters.AddWithValue("$occurrence", FormatLocal(advance));
                receipt.Parameters.AddWithValue("$note", note);
                receipt.ExecuteNonQuery();
            }
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                INSERT INTO Logs (ReminderId, ReminderTitle, Kind, OccurrenceLocal, LoggedUtc, Note)
                VALUES ($id,$t,$k,$o,$l,$n)
                """;
            cmd.Parameters.AddWithValue("$id", reminderId);
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$k", kind.ToString());
            cmd.Parameters.AddWithValue("$o", occurrence is DateTime oc ? FormatLocal(oc) : DBNull.Value);
            cmd.Parameters.AddWithValue("$l", DateTime.UtcNow.ToString("o"));
            cmd.Parameters.AddWithValue("$n", note);
            cmd.ExecuteNonQuery();
        }
    }

    public bool HasAdvanceLog(int reminderId, DateTime occurrence, int minutes)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*) FROM AdvanceReceipts
                WHERE ReminderId=$id AND OccurrenceLocal=$o AND Note=$n
                """;
            cmd.Parameters.AddWithValue("$id", reminderId);
            cmd.Parameters.AddWithValue("$o", FormatLocal(occurrence));
            cmd.Parameters.AddWithValue("$n", $"{minutes}m");
            return (long)cmd.ExecuteScalar()! > 0;
        }
    }

    public List<ReminderLogEntry> GetLogs(int limit = 500, string? kindFilter = null)
    {
        lock (_lock)
        {
            var list = new List<ReminderLogEntry>();
            using var cmd = _db.CreateCommand();
            cmd.CommandText = kindFilter is null
                ? "SELECT * FROM Logs ORDER BY LoggedUtc DESC LIMIT $lim"
                : "SELECT * FROM Logs WHERE Kind=$k ORDER BY LoggedUtc DESC LIMIT $lim";
            cmd.Parameters.AddWithValue("$lim", limit);
            if (kindFilter is not null) cmd.Parameters.AddWithValue("$k", kindFilter);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new ReminderLogEntry
                {
                    Id = r.GetInt32(0),
                    ReminderId = r.GetInt32(1),
                    ReminderTitle = r.GetString(2),
                    Kind = r.GetString(3),
                    Occurrence = r.IsDBNull(4) ? null : ParseLocal(r.GetString(4)),
                    LoggedUtc = DateTime.Parse(r.GetString(5), null, System.Globalization.DateTimeStyles.RoundtripKind),
                    Note = r.GetString(6)
                });
            }
            return list;
        }
    }

    public void ClearLogs()
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "DELETE FROM Logs";
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- Medication log ----------

    public void AddMedicationLog(Reminder m, DateTime occurrence, DoseStatus status)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                INSERT INTO MedicationLog (ReminderId, ReminderTitle, MedicationName, Dosage, OccurrenceLocal, Status, LoggedUtc)
                VALUES ($id,$t,$mn,$d,$o,$s,$l)
                ON CONFLICT(ReminderId, OccurrenceLocal) DO UPDATE SET Status=$s, LoggedUtc=$l
                """;
            cmd.Parameters.AddWithValue("$id", m.Id);
            cmd.Parameters.AddWithValue("$t", m.Title);
            cmd.Parameters.AddWithValue("$mn", m.MedicationName);
            cmd.Parameters.AddWithValue("$d", m.Dosage);
            cmd.Parameters.AddWithValue("$o", FormatLocal(occurrence));
            cmd.Parameters.AddWithValue("$s", status.ToString());
            cmd.Parameters.AddWithValue("$l", DateTime.UtcNow.ToString("o"));
            cmd.ExecuteNonQuery();
        }
    }

    public List<MedicationLogEntry> GetMedicationLog(int limit = 500)
    {
        lock (_lock)
        {
            var list = new List<MedicationLogEntry>();
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT * FROM MedicationLog ORDER BY LoggedUtc DESC LIMIT $lim";
            cmd.Parameters.AddWithValue("$lim", limit);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new MedicationLogEntry
                {
                    Id = r.GetInt32(0),
                    ReminderId = r.GetInt32(1),
                    ReminderTitle = r.GetString(2),
                    MedicationName = r.GetString(3),
                    Dosage = r.GetString(4),
                    Occurrence = ParseLocal(r.GetString(5)),
                    Status = r.GetString(6),
                    LoggedUtc = DateTime.Parse(r.GetString(7), null, System.Globalization.DateTimeStyles.RoundtripKind)
                });
            }
            return list;
        }
    }

    /// <summary>True if a dose was already logged for this reminder/occurrence.</summary>
    public bool HasDoseLog(int reminderId, DateTime occurrence)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM MedicationLog WHERE ReminderId=$id AND OccurrenceLocal=$o";
            cmd.Parameters.AddWithValue("$id", reminderId);
            cmd.Parameters.AddWithValue("$o", FormatLocal(occurrence));
            return (long)cmd.ExecuteScalar()! > 0;
        }
    }

    // ---------- Settings ----------

    public string? GetSetting(string key)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT Value FROM Settings WHERE Key=$k";
            cmd.Parameters.AddWithValue("$k", key);
            return cmd.ExecuteScalar() as string;
        }
    }

    public void SetSetting(string key, string value)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "INSERT INTO Settings(Key, Value) VALUES($k,$v) ON CONFLICT(Key) DO UPDATE SET Value=$v";
            cmd.Parameters.AddWithValue("$k", key);
            cmd.Parameters.AddWithValue("$v", value);
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- Helpers ----------

    internal static string FormatLocal(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss");
    internal static DateTime ParseLocal(string s) => DateTime.ParseExact(s, "yyyy-MM-ddTHH:mm:ss",
        System.Globalization.CultureInfo.InvariantCulture);

    private static List<DayOfWeek> ParseWeekDays(string s) =>
        s.Split(',', StringSplitOptions.RemoveEmptyEntries)
         .Select(x => (DayOfWeek)int.Parse(x)).ToList();

    private static List<int> ParseIntList(string s) =>
        s.Split(',', StringSplitOptions.RemoveEmptyEntries)
         .Select(int.Parse).ToList();

    /// <summary>Copy the database to a backup file (uses SQLite backup API-safe file copy with WAL checkpoint).</summary>
    public void BackupTo(string path)
    {
        lock (_lock)
        {
            if (Path.GetFullPath(path).Equals(Path.GetFullPath(DatabasePath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose a different file from the live database.");
            using var target = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = path, Pooling = false }.ToString());
            target.Open();
            _db.BackupDatabase(target);
        }
    }

    /// <summary>Replace the database file with a backup. Caller must re-open / restart.</summary>
    public void RestoreFrom(string backupPath)
    {
        lock (_lock)
        {
            ValidateBackup(backupPath);
            using var source = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = backupPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            source.Open();
            source.BackupDatabase(_db);
            ApplyPragmas();
            Migrate();
        }
    }

    public void Dispose() => _db.Dispose();
}
