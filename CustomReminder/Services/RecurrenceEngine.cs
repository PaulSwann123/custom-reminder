using CustomReminder.Models;

namespace CustomReminder.Services;

/// <summary>
/// Pure functions that compute occurrence times for every recurrence type.
/// All times are LOCAL wall-clock.
/// </summary>
public static class RecurrenceEngine
{
    /// <summary>Next occurrence strictly after <paramref name="after"/>, honouring End and MaxOccurrences.</summary>
    public static DateTime? NextAfter(Reminder r, DateTime after)
    {
        if (r.Interval < 1) return null;
        try { return ComputeNext(r, after); }
        catch (ArgumentOutOfRangeException) { return null; }
        catch (OverflowException) { return null; }
    }

    private static DateTime? ComputeNext(Reminder r, DateTime after)
    {
        if (r.MaxOccurrences is int max && r.FiredCount >= max) return null;
        if (r.Options.DailyTimes.Count > 0 && r.Recurrence is RecurrenceType.Days or RecurrenceType.Weeks)
        {
            DateTime? best = null;
            foreach (var time in r.Options.DailyTimes.Distinct().Where(t => t >= TimeSpan.Zero && t < TimeSpan.FromDays(1)))
            {
                var copy = r.Copy();
                copy.Options.DailyTimes.Clear();
                copy.Start = r.Start.Date + time;
                var candidate = NextAfter(copy, after < r.Start ? r.Start.AddTicks(-1) : after);
                if (candidate is { } c && (best is null || c < best)) best = c;
            }
            return best;
        }

        DateTime? next = r.Recurrence switch
        {
            RecurrenceType.None => NextOnce(r, after),
            RecurrenceType.Minutes => NextLinear(r, after, TimeSpan.FromMinutes),
            RecurrenceType.Hours => NextLinear(r, after, TimeSpan.FromHours),
            RecurrenceType.Days => NextLinear(r, after, TimeSpan.FromDays),
            RecurrenceType.Weeks => NextWeekly(r, after),
            RecurrenceType.Months => NextMonthly(r, after),
            RecurrenceType.Years => NextYearly(r, after),
            _ => null
        };

        if (next is DateTime n && r.End is DateTime end && n.Date > end.Date)
            return null;
        return next;
    }

    /// <summary>First occurrence at or after <paramref name="from"/> (for (re)scheduling after edits).</summary>
    public static DateTime? FirstAtOrAfter(Reminder r, DateTime from)
    {
        // NextAfter is strict; step back one second so "starts exactly now" still matches.
        return NextAfter(r, from == DateTime.MinValue ? from : from.AddTicks(-1));
    }

    /// <summary>All occurrences of the reminder inside a calendar day (for the calendar view).</summary>
    public static List<DateTime> OccurrencesOn(Reminder r, DateTime date, int cap = 1440)
    {
        r = r.Copy();
        var list = new List<DateTime>();
        var cursor = date.Date.AddSeconds(-1);
        var dayEnd = date.Date.AddDays(1);
        for (var i = 0; i < cap; i++)
        {
            var next = NextAfter(r, cursor);
            if (next is not DateTime n || n >= dayEnd) break;
            list.Add(n);
            r.FiredCount++;
            cursor = n;
        }
        return list;
    }

    private static DateTime? NextOnce(Reminder r, DateTime after)
    {
        // A one-shot fires once — only if its start is still ahead (missed ones are handled by the scheduler).
        return r.FiredCount == 0 && r.Start > after ? r.Start : null;
    }

    private static DateTime NextLinear(Reminder r, DateTime after, Func<double, TimeSpan> unit)
    {
        var step = unit(r.Interval);
        if (r.Start > after) return r.Start;

        var elapsed = after - r.Start;
        var steps = elapsed.Ticks / step.Ticks + 1;
        var candidate = r.Start.AddTicks(checked(step.Ticks * steps));
        if (candidate <= after) candidate = candidate.AddTicks(step.Ticks);
        return candidate;
    }

    private static DateTime? NextWeekly(Reminder r, DateTime after)
    {
        var days = r.WeekDays.Count > 0 ? r.WeekDays : new List<DayOfWeek> { r.Start.DayOfWeek };
        var time = r.Start.TimeOfDay;
        var startWeek = r.Start.Date.AddDays(-(int)r.Start.DayOfWeek);

        // Iterate candidate days; bounded by the recurrence end or a safety cap.
        var limit = r.End ?? DateTime.MaxValue.AddDays(-1);
        for (var d = after.Date; d <= limit.Date; d = d.AddDays(1))
        {
            var week = d.AddDays(-(int)d.DayOfWeek);
            var weeksSinceStart = (int)((week - startWeek).TotalDays / 7);
            if (weeksSinceStart % r.Interval != 0) continue;
            if (!days.Contains(d.DayOfWeek)) continue;
            if (d < r.Start.Date) continue;
            var candidate = d + time;
            if (candidate > after && candidate >= r.Start) return candidate;
        }
        return null;
    }

    private static DateTime? NextMonthly(Reminder r, DateTime after)
    {
        var day = r.Start.Day;
        var time = r.Start.TimeOfDay;
        var anchor = new DateTime(r.Start.Year, r.Start.Month, 1);

        var limit = r.End ?? DateTime.MaxValue;
        var elapsed = Math.Max(0, (after.Year - r.Start.Year) * 12 + after.Month - r.Start.Month);
        var months = elapsed / r.Interval;
        var cursor = anchor.AddMonths(months * r.Interval);
        while (cursor <= limit)
        {
            var year = cursor.Year;
            var month = cursor.Month;
            var dim = DateTime.DaysInMonth(year, month);
            if (day <= dim)
            {
                var candidate = new DateTime(year, month, day) + time;
                if (candidate > after && candidate >= r.Start) return candidate;
            }
            months++;
            cursor = anchor.AddMonths(months * r.Interval);
        }
        return null;
    }

    private static DateTime? NextYearly(Reminder r, DateTime after)
    {
        var month = r.Start.Month;
        var day = r.Start.Day;
        var time = r.Start.TimeOfDay;

        var limit = r.End ?? DateTime.MaxValue;
        var elapsed = Math.Max(0, after.Year - r.Start.Year);
        for (var year = r.Start.Year + elapsed / r.Interval * r.Interval; year <= limit.Year; year += r.Interval)
        {
            var dim = DateTime.DaysInMonth(year, month);
            if (day > dim) continue; // e.g. Feb 29 on non-leap years: skip
            var candidate = new DateTime(year, month, day) + time;
            if (candidate > after && candidate >= r.Start) return candidate;
        }
        return null;
    }
}
