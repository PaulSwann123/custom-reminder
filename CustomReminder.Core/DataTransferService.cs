using System.Text.Json;
using CustomReminder.Models;
namespace CustomReminder.Services;

public sealed class DataExport
{
    public int Version { get; set; } = 1;
    public List<Reminder> Reminders { get; set; } = new();
    public List<Category> Categories { get; set; } = new();
    public List<ProductivityItem> Items { get; set; } = new();
}

public sealed class DataTransferService(DatabaseService db)
{
    public string ExportJson() => JsonSerializer.Serialize(new DataExport {
        Reminders = db.GetReminders(), Categories = db.GetCategories(), Items = db.GetItems()
    }, new JsonSerializerOptions { WriteIndented = true });

    public DataExport Read(string json)
    {
        if (json.Length > 20_000_000) throw new InvalidDataException("Import is too large (maximum 20 MB).");
        var data = JsonSerializer.Deserialize<DataExport>(json) ?? throw new InvalidDataException("Empty import.");
        if (data.Version != 1) throw new InvalidDataException("Unsupported export version.");
        if (data.Reminders.Count > 10000 || data.Items.Count > 10000) throw new InvalidDataException("Import exceeds 10,000 items.");
        foreach (var r in data.Reminders) ReminderValidation.Validate(r);
        if (data.Items.Any(i => string.IsNullOrWhiteSpace(i.Title) || !Enum.IsDefined(i.Kind)))
            throw new InvalidDataException("Invalid productivity item.");
        return data;
    }

    // Imports as disabled copies: never silently starts alarms or bypasses the active reminder limit.
    public void Import(DataExport data)
    {
        db.Atomic(() =>
        {
            var categories = new Dictionary<int, int>();
            foreach (var c in data.Categories)
            {
                var copy = new Category { Name = c.Name, Color = c.Color };
                db.UpsertCategory(copy);
                categories[c.Id] = copy.Id;
            }
            foreach (var c in data.Categories.Where(c => c.ParentId.HasValue))
                if (categories.TryGetValue(c.ParentId!.Value, out var parent))
                    db.UpsertCategory(new() { Id = categories[c.Id], Name = c.Name, Color = c.Color, ParentId = parent });
            foreach (var r in data.Reminders)
            {
                r.Id = 0; r.IsEnabled = false; r.NextTrigger = null; r.SnoozeUntil = null;
                r.LastFiredKey = null; r.FiredCount = 0;
                r.CategoryId = r.CategoryId is int id && categories.TryGetValue(id, out var mapped) ? mapped : null;
                // Sound files are local to the originating device; import via the editor if needed.
                r.SoundPath = null;
                db.UpsertReminder(r);
            }
            foreach (var item in data.Items)
            {
                item.Id = Guid.NewGuid().ToString("N");
                db.SaveItem(item);
            }
        });
    }
}
