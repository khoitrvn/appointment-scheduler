using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using NodaTime;
using Scheduler.Application.Abstractions;
using Scheduler.Application.Telemetry;
using Scheduler.Domain.Scheduling;

namespace Scheduler.Application.Booking;

public sealed record BookAppointmentCommand(
    Guid DealershipId,
    Guid IdempotencyKey,
    Guid ServiceTypeId,
    Guid CustomerId,
    Guid VehicleId,
    Instant DesiredStartTime);

public enum BookingFailure
{
    DealershipNotFound,
    ServiceTypeNotFound,
    CustomerNotFound,
    VehicleNotFound,
    IdempotencyKeyReused,
}

/// <summary>Booked (possibly a replay), refused by the schedule, or not processable.</summary>
public sealed record BookAppointmentResult(
    AppointmentDetails? Appointment = null,
    bool Replayed = false,
    RejectionReason? Rejection = null,
    BookingFailure? Failure = null);

/// <summary>
/// Use case "book an appointment". Orchestrates only: transaction, Dealership lock, idempotency,
/// loading the aggregate, calling the domain, saving. Every booking rule lives in WorkshopSchedule.
/// </summary>
public sealed partial class BookAppointmentHandler(
    IUnitOfWorkFactory unitOfWork,
    IDealershipLock dealershipLock,
    IIdempotencyStore idempotency,
    IReferenceDataReader referenceData,
    IWorkshopScheduleRepository schedules,
    IAppointmentReader appointments,
    IAllocationPolicyProvider policies,
    IClock clock,
    ILogger<BookAppointmentHandler> logger)
{
    public async Task<BookAppointmentResult> HandleAsync(BookAppointmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        using var activity = SchedulerTelemetry.ActivitySource.StartActivity("BookAppointment");
        activity?.SetTag("dealership.id", command.DealershipId);
        var started = Stopwatch.GetTimestamp();

        var result = await BookAsync(command, cancellationToken);

        var (outcome, reason) = Describe(result);
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        SchedulerTelemetry.Bookings.Add(1, new("outcome", outcome), new("reason", reason));
        SchedulerTelemetry.BookingDuration.Record(elapsed, new KeyValuePair<string, object?>("outcome", outcome));
        if (result.Replayed)
        {
            SchedulerTelemetry.IdempotencyReplays.Add(1, new KeyValuePair<string, object?>("result", "replayed"));
        }
        else if (result.Failure == BookingFailure.IdempotencyKeyReused)
        {
            SchedulerTelemetry.IdempotencyReplays.Add(1, new KeyValuePair<string, object?>("result", "key_reused"));
        }

        activity?.SetTag("booking.outcome", outcome);
        activity?.SetTag("booking.reason", reason);
        LogOutcome(logger, command.DealershipId, command.ServiceTypeId, outcome, reason, result.Appointment?.Id, result.Replayed, elapsed);
        return result;
    }

    private async Task<BookAppointmentResult> BookAsync(BookAppointmentCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);

        // 1. Lock first: everything below sees a schedule no other booking can change (BR-7).
        var dealership = await dealershipLock.AcquireAsync(command.DealershipId, cancellationToken);
        if (dealership is null)
        {
            return new BookAppointmentResult(Failure: BookingFailure.DealershipNotFound);
        }

        // 2. Idempotency under the lock, before the schedule: a retry returns the original answer
        //    even if its own booking has filled the slot since (BR-10).
        //    An expired key is forgotten: removed here and treated as a new request.
        var now = clock.GetCurrentInstant();
        var requestHash = Hash(command);
        var previous = await idempotency.FindAsync(command.DealershipId, command.IdempotencyKey, cancellationToken);
        if (previous is not null && previous.IsExpiredAt(now))
        {
            await idempotency.RemoveAsync(command.DealershipId, command.IdempotencyKey, cancellationToken);
            previous = null;
        }

        if (previous is not null)
        {
            return previous.IsRetryOf(Operation, requestHash)
                ? new BookAppointmentResult(await appointments.FindAsync(command.DealershipId, previous.ResourceId, cancellationToken), Replayed: true)
                : new BookAppointmentResult(Failure: BookingFailure.IdempotencyKeyReused);
        }

        // 3. References must exist in this Dealership (S-13).
        var serviceType = await referenceData.FindServiceTypeAsync(command.ServiceTypeId, cancellationToken);
        if (serviceType is null)
        {
            return new BookAppointmentResult(Failure: BookingFailure.ServiceTypeNotFound);
        }

        if (!await referenceData.CustomerExistsAsync(command.DealershipId, command.CustomerId, cancellationToken))
        {
            return new BookAppointmentResult(Failure: BookingFailure.CustomerNotFound);
        }

        if (!await referenceData.VehicleExistsAsync(command.DealershipId, command.VehicleId, cancellationToken))
        {
            return new BookAppointmentResult(Failure: BookingFailure.VehicleNotFound);
        }

        // 4. Load the aggregate and let the domain decide.
        var day = WorkshopSchedule.DayOf(command.DesiredStartTime, dealership.Timezone);
        WorkshopSchedule schedule;
        using (SchedulerTelemetry.ActivitySource.StartActivity("LoadSchedulingContext"))
        {
            schedule = await schedules.LoadAsync(dealership, day, policies.Resolve(dealership.AllocationPolicy), cancellationToken);
        }

        BookingResult result;
        using (SchedulerTelemetry.ActivitySource.StartActivity("EvaluateAvailability"))
        {
            result = schedule.Book(
                new BookingRequest(command.CustomerId, command.VehicleId, serviceType, command.DesiredStartTime), now);
        }

        if (!result.IsBooked)
        {
            return new BookAppointmentResult(Rejection: result.Rejection);
        }

        // 5. Appointment, AppointmentBooked (outbox) and idempotency record commit together.
        using (SchedulerTelemetry.ActivitySource.StartActivity("PersistAppointment"))
        {
            await schedules.SaveAsync(schedule, cancellationToken);
            await idempotency.AddAsync(
                new IdempotentRequest(
                    command.DealershipId, command.IdempotencyKey, Operation, requestHash, result.Appointment!.Id,
                    now, now + IdempotentRequest.Retention),
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new BookAppointmentResult(await appointments.FindAsync(command.DealershipId, result.Appointment.Id, cancellationToken));
    }

    /// <summary>Metric/log values: outcome booked|rejected|failed, reason in the API's UPPER_SNAKE vocabulary.</summary>
    private static (string Outcome, string Reason) Describe(BookAppointmentResult result) => result switch
    {
        { Appointment: not null } => ("booked", "NONE"),
        { Rejection: { } r } => ("rejected", ToCode(r.ToString())),
        { Failure: { } f } => ("failed", ToCode(f.ToString())),
        _ => ("failed", "UNKNOWN"),
    };

    /// <summary>NoEligibleBay -> NO_ELIGIBLE_BAY.</summary>
    private static string ToCode(string name) =>
        string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + c : c.ToString())).ToUpperInvariant();

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Booking {Outcome} ({Reason}) for dealership {DealershipId}, service type {ServiceTypeId}, appointment {AppointmentId}, replay {IdempotentReplay}, {DurationMs} ms")]
    private static partial void LogOutcome(
        ILogger logger, Guid dealershipId, Guid serviceTypeId, string outcome, string reason, Guid? appointmentId, bool idempotentReplay, double durationMs);

    /// <summary>SHA-256 of the request content (not the key), to tell a retry from a different request.</summary>
    /// <summary>Operation name stored with the key, so one key cannot be replayed against another endpoint.</summary>
    public const string Operation = "BookAppointment";

    private static string Hash(BookAppointmentCommand c)
    {
        var canonical = string.Join('|',
            c.ServiceTypeId.ToString("N"), c.CustomerId.ToString("N"), c.VehicleId.ToString("N"),
            c.DesiredStartTime.ToUnixTimeTicks().ToString(CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
