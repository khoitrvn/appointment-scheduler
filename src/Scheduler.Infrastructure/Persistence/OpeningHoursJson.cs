using System.Globalization;
using System.Text.Json;
using NodaTime;
using NodaTime.Text;
using Scheduler.Domain.Scheduling;

namespace Scheduler.Infrastructure.Persistence;

/// <summary>Reads the dealership.opening_hours jsonb, e.g. {"Mon": ["08:00","17:00"], ..., "Sun": null}.</summary>
internal static class OpeningHoursJson
{
    private static readonly LocalTimePattern Pattern = LocalTimePattern.Create("HH:mm", CultureInfo.InvariantCulture);

    private static readonly Dictionary<string, IsoDayOfWeek> Days = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Mon"] = IsoDayOfWeek.Monday, ["Tue"] = IsoDayOfWeek.Tuesday, ["Wed"] = IsoDayOfWeek.Wednesday,
        ["Thu"] = IsoDayOfWeek.Thursday, ["Fri"] = IsoDayOfWeek.Friday, ["Sat"] = IsoDayOfWeek.Saturday,
        ["Sun"] = IsoDayOfWeek.Sunday,
    };

    public static OpeningHours Parse(string json)
    {
        var raw = JsonSerializer.Deserialize<Dictionary<string, string[]?>>(json) ?? [];
        var days = new Dictionary<IsoDayOfWeek, (LocalTime, LocalTime)>();
        foreach (var (key, window) in raw)
        {
            if (window is null)
            {
                continue;
            }

            if (!Days.TryGetValue(key, out var day) || window.Length != 2)
            {
                throw new FormatException($"Invalid opening hours entry '{key}'.");
            }

            days[day] = (Pattern.Parse(window[0]).Value, Pattern.Parse(window[1]).Value);
        }

        return OpeningHours.Create(days);
    }
}
