using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Scheduler.Application.Telemetry;

/// <summary>
/// Business telemetry for the booking use case (docs/design/system-design.md, section 5).
/// Plain BCL instruments: the Api layer subscribes OpenTelemetry to <see cref="Name"/>.
/// dealership_id is never a metric tag (high cardinality); it goes on spans and logs.
/// </summary>
public static class SchedulerTelemetry
{
    public const string Name = "Scheduler";

    public static readonly ActivitySource ActivitySource = new(Name);

    private static readonly Meter Meter = new(Name);

    /// <summary>Booking outcomes; tags outcome (booked/rejected/failed) and reason.</summary>
    public static readonly Counter<long> Bookings = Meter.CreateCounter<long>(
        "scheduler.bookings", unit: "{booking}", description: "Booking requests by outcome and reason.");

    /// <summary>End-to-end use case duration; SLO p95 &lt; 300 ms.</summary>
    public static readonly Histogram<double> BookingDuration = Meter.CreateHistogram<double>(
        "scheduler.booking.duration", unit: "ms", description: "Duration of the BookAppointment use case.");

    /// <summary>Time spent waiting for the Dealership row lock; p95 &gt; 100 ms is the signal to move to finer-grained locks.</summary>
    public static readonly Histogram<double> LockWait = Meter.CreateHistogram<double>(
        "scheduler.lock.wait", unit: "ms", description: "Wait for the Dealership lock.");

    /// <summary>Requests answered from the idempotency record; tag result (replayed/key_reused).</summary>
    public static readonly Counter<long> IdempotencyReplays = Meter.CreateCounter<long>(
        "scheduler.idempotency.replays", unit: "{request}", description: "Retries recognised by Idempotency-Key.");
}
