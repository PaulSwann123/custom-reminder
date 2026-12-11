using System.Text.Json;
using CustomReminder.Models;
using Microsoft.Data.Sqlite;

namespace CustomReminder.Services;

public sealed partial class DatabaseService
{
    private void UpgradeSchema()
    {
        Atomic(() =>
        {
            AddColumn("Reminders", "OptionsJson", "TEXT NOT NULL DEFAULT '{}'");
            AddColumn("Categories", "ParentId", "INTEGER NULL REFERENCES Categories(Id) ON DELETE SET NULL");
            Execute("""
                CREATE TABLE IF NOT EXISTS Occurrences (
                    ReminderId INTEGER NOT NULL REFERENCES Reminders(Id) ON DELETE CASCADE,
                    WallTime TEXT NOT NULL, Status TEXT NOT NULL,
                    SnoozeUtc TEXT NULL, UpdatedUtc TEXT NOT NULL,
                    PRIMARY KEY(ReminderId, WallTime));
                CREATE INDEX IF NOT EXISTS IX_Occurrences_Status ON Occurrences(Status);
                CREATE TABLE IF NOT EXISTS AdvanceReceipts (
                    ReminderId INTEGER NOT NULL, OccurrenceLocal TEXT NOT NULL, Note TEXT NOT NULL,
                    PRIMARY KEY(ReminderId, OccurrenceLocal, Note));
                INSERT OR IGNORE INTO AdvanceReceipts
                    SELECT ReminderId, OccurrenceLocal, Note FROM Logs
                    WHERE Kind='Advance' AND OccurrenceLocal IS NOT NULL;
                CREATE TABLE IF NOT EXISTS Documents (
                    Id TEXT PRIMARY KEY, Kind TEXT NOT NULL, Json TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS Activity (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT, ItemId TEXT NOT NULL,
                    Kind TEXT NOT NULL, Day TEXT NOT NULL, Minutes INTEGER NOT NULL DEFAULT 0,
                    UNIQUE(ItemId, Kind, Day));
                DELETE FROM MedicationLog WHERE Id NOT IN (
                    SELECT MAX(Id) FROM MedicationLog GROUP BY ReminderId, OccurrenceLocal);
                CREATE UNIQUE INDEX IF NOT EXISTS UX_Medication_Occurrence
                    ON MedicationLog(ReminderId, OccurrenceLocal);
                PRAGMA user_version=2;
                """);
        });
    }

    private void AddColumn(string table, string name, string definition)
    {
        using var check = _db.CreateCommand();
        check.CommandText = $"PRAGMA table_info({table})";
        using var reader = check.ExecuteReader();
        var found = false;
        while (reader.Read()) found |= reader.GetString(1) == name;
        reader.Close();
        if (!found) Execute($"ALTER TABLE {table} ADD COLUMN {name} {definition}");
    }

    private void Execute(string sql)
    {
        using var command = _db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public void Atomic(Action action)
    {
        lock (_lock)
        {
            Execute("BEGIN IMMEDIATE");
            try { action(); Execute("COMMIT"); }
            catch { Execute("ROLLBACK"); throw; }
        }
    }

    public void SetOccurrence(int id, DateTime wallTime, string status, DateTimeOffset? snoozeUtc = null)
    {
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = """
                INSERT INTO Occurrences(ReminderId,WallTime,Status,SnoozeUtc,UpdatedUtc)
                VALUES($id,$wall,$status,$snooze,$now)
                ON CONFLICT(ReminderId,WallTime) DO UPDATE SET
                    Status=$status,SnoozeUtc=$snooze,UpdatedUtc=$now
                """;
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$wall", FormatLocal(wallTime));
            command.Parameters.AddWithValue("$status", status);
            command.Parameters.AddWithValue("$snooze", snoozeUtc is { } s ? s.ToUniversalTime().ToString("o") : DBNull.Value);
            command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("o"));
            command.ExecuteNonQuery();
        }
    }

    public List<OccurrenceState> GetOccurrences(int? reminderId = null, bool pendingOnly = true)
    {
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = "SELECT ReminderId,WallTime,Status,SnoozeUtc FROM Occurrences WHERE " +
                (pendingOnly ? "Status IN ('Pending','Snoozed')" : "1=1") +
                (reminderId.HasValue ? " AND ReminderId=$id" : "") + " ORDER BY WallTime";
            if (reminderId.HasValue) command.Parameters.AddWithValue("$id", reminderId.Value);
            using var reader = command.ExecuteReader();
            var result = new List<OccurrenceState>();
            while (reader.Read()) result.Add(new(reader.GetInt32(0), ParseLocal(reader.GetString(1)),
                reader.GetString(2), reader.IsDBNull(3) ? null : DateTimeOffset.Parse(reader.GetString(3))));
            return result;
        }
    }

    public void CancelPending(int id)
    {
        lock (_lock)
        {
            using var c = _db.CreateCommand();
            c.CommandText = "UPDATE Occurrences SET Status='Cancelled',SnoozeUtc=NULL WHERE ReminderId=$id AND Status IN ('Pending','Snoozed')";
            c.Parameters.AddWithValue("$id", id);
            c.ExecuteNonQuery();
        }
    }

    public List<ProductivityItem> GetItems(ProductivityKind? kind = null)
    {
        lock (_lock)
        {
            using var c = _db.CreateCommand();
            c.CommandText = "SELECT Json FROM Documents" + (kind.HasValue ? " WHERE Kind=$kind" : "");
            if (kind.HasValue) c.Parameters.AddWithValue("$kind", kind.ToString()!);
            using var reader = c.ExecuteReader();
            var items = new List<ProductivityItem>();
            while (reader.Read())
            {
                var item = JsonSerializer.Deserialize<ProductivityItem>(reader.GetString(0));
                if (item is not null) items.Add(item);
            }
            return items.OrderBy(i => i.Order).ThenBy(i => i.Title).ToList();
        }
    }

    public void SaveItem(ProductivityItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Title)) throw new ArgumentException("Enter a title.");
        lock (_lock)
        {
            using var c = _db.CreateCommand();
            c.CommandText = "INSERT INTO Documents VALUES($id,$kind,$json) ON CONFLICT(Id) DO UPDATE SET Kind=$kind,Json=$json";
            c.Parameters.AddWithValue("$id", item.Id);
            c.Parameters.AddWithValue("$kind", item.Kind.ToString());
            c.Parameters.AddWithValue("$json", JsonSerializer.Serialize(item));
            c.ExecuteNonQuery();
        }
    }

    public void DeleteItem(string id)
    {
        lock (_lock)
        {
            using var c = _db.CreateCommand();
            c.CommandText = "DELETE FROM Documents WHERE Id=$id";
            c.Parameters.AddWithValue("$id", id);
            c.ExecuteNonQuery();
        }
    }

    public void RecordActivity(string id, string kind, DateTime day, int minutes = 0, bool remove = false)
    {
        lock (_lock)
        {
            using var c = _db.CreateCommand();
            c.CommandText = remove
                ? "DELETE FROM Activity WHERE ItemId=$id AND Kind=$kind AND Day=$day"
                : "INSERT OR IGNORE INTO Activity(ItemId,Kind,Day,Minutes) VALUES($id,$kind,$day,$minutes)";
            c.Parameters.AddWithValue("$id", id);
            c.Parameters.AddWithValue("$kind", kind);
            c.Parameters.AddWithValue("$day", day.ToString("yyyy-MM-dd"));
            if (!remove) c.Parameters.AddWithValue("$minutes", minutes);
            c.ExecuteNonQuery();
        }
    }

    public List<ActivitySummary> GetActivity(DateTime from, DateTime to)
    {
        lock (_lock)
        {
            using var c = _db.CreateCommand();
            c.CommandText = """
                SELECT Day,Kind,COUNT(*),SUM(Minutes) FROM Activity
                WHERE Day >= $from AND Day <= $to GROUP BY Day,Kind ORDER BY Day DESC
                """;
            c.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
            c.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
            using var reader = c.ExecuteReader();
            var result = new List<ActivitySummary>();
            while (reader.Read()) result.Add(new(reader.GetString(0), reader.GetString(1),
                reader.GetInt32(2), reader.GetInt32(3)));
            return result;
        }
    }

    public static void ValidateBackup(string path)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open();
        using var c = db.CreateCommand();
        c.CommandText = "PRAGMA quick_check";
        if (c.ExecuteScalar() as string != "ok") throw new InvalidDataException("This database failed its integrity check.");
        c.CommandText = "PRAGMA user_version";
        if (Convert.ToInt32(c.ExecuteScalar()) > 2) throw new InvalidDataException("This backup requires a newer app.");
        c.CommandText = "SELECT Title,StartLocal FROM Reminders LIMIT 1; SELECT Key,Value FROM Settings LIMIT 1";
        c.ExecuteNonQuery();
    }

    public void DeleteUserData()
    {
        Atomic(() => Execute("""
            DELETE FROM Occurrences; DELETE FROM Reminders; DELETE FROM MedicationLog;
            DELETE FROM Logs; DELETE FROM AdvanceReceipts; DELETE FROM Categories; DELETE FROM Documents; DELETE FROM Activity;
            DELETE FROM Settings WHERE Key NOT IN ('StoreEntitlement','AppLock');
            """));
        lock (_lock) { Execute("PRAGMA wal_checkpoint(TRUNCATE)"); Execute("VACUUM"); }
    }

    public void RestoreDeletedReminder(Reminder deleted)
    {
        lock (_lock)
        {
            var copy = deleted.Copy();
            var originalId = copy.Id;
            copy.Id = 0; copy.IsEnabled = false; copy.NextTrigger = null; copy.SnoozeUntil = null;
            if (copy.CategoryId is int category && !GetCategories().Any(c => c.Id == category)) copy.CategoryId = null;
            UpsertReminder(copy);
            using var c = _db.CreateCommand();
            c.CommandText = "UPDATE Reminders SET Id=$original WHERE Id=$new";
            c.Parameters.AddWithValue("$original", originalId);
            c.Parameters.AddWithValue("$new", copy.Id);
            c.ExecuteNonQuery();
        }
    }
}

public sealed record OccurrenceState(int ReminderId, DateTime WallTime, string Status, DateTimeOffset? SnoozeUtc);
public sealed record ActivitySummary(string Day, string Kind, int Count, int Minutes)
{
    public string Display => $"{Day} · {Kind}: {Count}" + (Minutes > 0 ? $" · {Minutes} min" : "");
}
