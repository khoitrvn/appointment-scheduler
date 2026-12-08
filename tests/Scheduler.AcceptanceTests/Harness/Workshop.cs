namespace Scheduler.AcceptanceTests.Harness;

/// <summary>
/// Fixed calendar for readable scenarios. All dates are far in the future so they are never IN_THE_PAST.
/// Monday 2030-01-07 in Europe/London is UTC+0, so "09:00" local equals 09:00Z.
/// </summary>
public static class Workshop
{
    public const string London = "Europe/London";

    /// <summary>A winter Monday (GMT, UTC+0).</summary>
    public static readonly DateOnly Monday = new(2030, 1, 7);

    /// <summary>Monday after British Summer Time starts on Sunday 2030-03-31 (BST, UTC+1).</summary>
    public static readonly DateOnly MondayAfterClocksGoForward = new(2030, 4, 1);

    /// <summary>A time in UTC on <see cref="Monday"/>, e.g. At("09:00").</summary>
    public static DateTimeOffset At(string hhmm) => AtUtc(Monday, hhmm);

    public static DateTimeOffset AtUtc(DateOnly day, string hhmm) =>
        new(day.ToDateTime(TimeOnly.Parse(hhmm, System.Globalization.CultureInfo.InvariantCulture)), TimeSpan.Zero);

    /// <summary>Same open–close window Monday to Saturday, closed Sunday.</summary>
    public static OpeningHours Open(string open, string close) => new(open, close);
}

public sealed record OpeningHours(string Open, string Close);
