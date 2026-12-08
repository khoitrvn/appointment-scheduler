using NodaTime;

namespace Scheduler.Domain.Scheduling;

/// <summary>
/// Weekly opening hours of a Dealership in its local time: at most one open–close window per day.
/// A day without a window is closed. Nothing is closed by default; it all comes from configuration.
/// </summary>
public sealed class OpeningHours
{
    private readonly IReadOnlyDictionary<IsoDayOfWeek, (LocalTime Open, LocalTime Close)> _days;

    private OpeningHours(IReadOnlyDictionary<IsoDayOfWeek, (LocalTime Open, LocalTime Close)> days) => _days = days;

    public static OpeningHours Create(IReadOnlyDictionary<IsoDayOfWeek, (LocalTime Open, LocalTime Close)> days)
    {
        ArgumentNullException.ThrowIfNull(days);
        foreach (var (day, (open, close)) in days)
        {
            if (close <= open)
            {
                throw new ArgumentException($"Closing time must be after opening time on {day}.", nameof(days));
            }
        }

        return new OpeningHours(new Dictionary<IsoDayOfWeek, (LocalTime, LocalTime)>(days));
    }

    public bool IsOpenOn(IsoDayOfWeek day) => _days.ContainsKey(day);

    /// <summary>
    /// The opening window of a local date as UTC instants, or null when closed.
    /// Converted with the Dealership's Timezone, so it is right on daylight-saving days (BR-8).
    /// </summary>
    public ServiceWindow? WindowOn(LocalDate date, DateTimeZone timezone)
    {
        ArgumentNullException.ThrowIfNull(timezone);
        if (!_days.TryGetValue(date.DayOfWeek, out var hours))
        {
            return null;
        }

        var open = (date + hours.Open).InZoneLeniently(timezone).ToInstant();
        var close = (date + hours.Close).InZoneLeniently(timezone).ToInstant();
        return new ServiceWindow(open, close);
    }
}
