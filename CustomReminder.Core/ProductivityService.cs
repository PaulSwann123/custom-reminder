using CustomReminder.Models;
namespace CustomReminder.Services;

public sealed class ProductivityService(DatabaseService db)
{
    public void SetCompleted(ProductivityItem item, bool completed, DateTime day)
    {
        var key = day.ToString("yyyy-MM-dd");
        db.Atomic(() =>
        {
            if (item.Kind is ProductivityKind.Habit or ProductivityKind.Routine)
            {
                item.CompletedDays.Remove(key);
                if (completed) item.CompletedDays.Add(key);
            }
            else item.CompletedUtc = completed ? DateTime.UtcNow : null;
            db.SaveItem(item);
            db.RecordActivity(item.Id, item.Kind.ToString(), day, remove: !completed);
        });
    }

    public void ResetRoutineForDay(ProductivityItem item, DateTime day)
    {
        if (item.Kind != ProductivityKind.Routine || item.ChecklistDay == day.ToString("yyyy-MM-dd")) return;
        item.ChecklistDay = day.ToString("yyyy-MM-dd");
        item.Checklist.ForEach(c => c.Done = false);
        db.SaveItem(item);
    }

    public int HabitStreak(ProductivityItem item, DateTime today)
    {
        var days = item.CompletedDays.ToHashSet();
        var cursor = days.Contains(today.ToString("yyyy-MM-dd")) ? today : today.AddDays(-1);
        var streak = 0;
        for (var i = 0; i < 36500; i++, cursor = cursor.AddDays(-1))
        {
            if (item.WeekDays.Count > 0 && !item.WeekDays.Contains(cursor.DayOfWeek)) continue;
            if (!days.Contains(cursor.ToString("yyyy-MM-dd"))) break;
            streak++;
        }
        return streak;
    }
}
