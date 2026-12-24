using DevInstance.DevCoreApp.Shared.Utils.Core;

namespace DevInstance.DevCoreApp.Client.Services.Core.Time;

public sealed class LocalTimeService : ILocalTimeService
{
    public TimeZoneInfo TimeZone { get; private set; } = TimeZoneInfo.Local;

    public event Action? Changed;

    public void SetTimeZone(string? timeZoneId)
    {
        // In WebAssembly TimeZoneInfo.Local is the browser's zone.
        var zone = DateTimeExtensions.ResolveTimeZone(timeZoneId) ?? TimeZoneInfo.Local;
        if (zone.Id != TimeZone.Id)
        {
            TimeZone = zone;
            Changed?.Invoke();
        }
    }

    public DateTime ToLocal(DateTime utc)
    {
        var asUtc = utc.Kind switch
        {
            DateTimeKind.Utc => utc,
            DateTimeKind.Local => utc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
        };
        // Unspecified kind: the result is wall-clock time in TimeZone, which is not necessarily
        // the browser's zone, so it must not claim to be DateTimeKind.Local.
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(asUtc, TimeZone), DateTimeKind.Unspecified);
    }

    public DateTime ToUtc(DateTime local)
    {
        if (local.Kind == DateTimeKind.Utc)
        {
            return local;
        }

        var wallClock = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (TimeZone.IsInvalidTime(wallClock))
        {
            // Inside a DST spring-forward gap: that clock time never happens. Move past the gap.
            wallClock = wallClock.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(wallClock, TimeZone);
    }

    public string Format(DateTime? utc, string format = "g", string empty = "") =>
        utc.HasValue ? ToLocal(utc.Value).ToString(format) : empty;
}
