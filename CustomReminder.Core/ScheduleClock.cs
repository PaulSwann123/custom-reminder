using CustomReminder.Models;
namespace CustomReminder.Services;

public static class ScheduleClock
{
    public static TimeZoneInfo Zone(Reminder r) => string.IsNullOrEmpty(r.Options.TimeZoneId)
        ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(r.Options.TimeZoneId);
    public static DateTime WallNow(Reminder r, DateTimeOffset now) => TimeZoneInfo.ConvertTime(now, Zone(r)).DateTime;

    public static DateTimeOffset ToInstant(Reminder r, DateTime wall)
    {
        var zone = Zone(r);
        wall = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(wall)) wall = wall.AddMinutes(1);
        var offset = zone.IsAmbiguousTime(wall) ? zone.GetAmbiguousTimeOffsets(wall).Max() : zone.GetUtcOffset(wall);
        return new DateTimeOffset(wall, offset);
    }

    public static bool IsQuiet(DateTime local, bool enabled, TimeSpan start, TimeSpan end) =>
        enabled && (start == end || (start < end
            ? local.TimeOfDay >= start && local.TimeOfDay < end
            : local.TimeOfDay >= start || local.TimeOfDay < end));
}
