using NodaTime;

namespace Scheduler.Domain.Scheduling;

/// <summary>
/// Half-open time range [Start, End) in UTC instants (BR-3).
/// Two windows that only touch (one ends when the other starts) do not overlap.
/// </summary>
public readonly record struct ServiceWindow
{
    public ServiceWindow(Instant start, Instant end)
    {
        if (end <= start)
        {
            throw new ArgumentException($"ServiceWindow end ({end}) must be after start ({start}).", nameof(end));
        }

        Start = start;
        End = end;
    }

    public Instant Start { get; }
    public Instant End { get; }
    public Duration Length => End - Start;

    public static ServiceWindow StartingAt(Instant start, Duration length) => new(start, start + length);

    public bool Overlaps(ServiceWindow other) => Start < other.End && other.Start < End;

    public bool Contains(ServiceWindow other) => Start <= other.Start && other.End <= End;

    public override string ToString() => $"[{Start}, {End})";
}
