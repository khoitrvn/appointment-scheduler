using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NodaTime;
using Scheduler.Application.Abstractions;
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
public sealed class BookAppointmentHandler(
    IUnitOfWorkFactory unitOfWork,
    IDealershipLock dealershipLock,
    IIdempotencyStore idempotency,
    IReferenceDataReader referenceData,
    IWorkshopScheduleRepository schedules,
    IAppointmentReader appointments,
    IAllocationPolicyProvider policies,
    IClock clock)
{
    public async Task<BookAppointmentResult> HandleAsync(BookAppointmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);

        // 1. Lock first: everything below sees a schedule no other booking can change (BR-7).
        var dealership = await dealershipLock.AcquireAsync(command.DealershipId, cancellationToken);
        if (dealership is null)
        {
            return new BookAppointmentResult(Failure: BookingFailure.DealershipNotFound);
        }

        // 2. Idempotency under the lock, before the schedule: a retry returns the original answer
        //    even if its own booking has filled the slot since (BR-10).
        var requestHash = Hash(command);
        var previous = await idempotency.FindAsync(command.DealershipId, command.IdempotencyKey, cancellationToken);
        if (previous is not null)
        {
            return previous.RequestHash == requestHash
                ? new BookAppointmentResult(await appointments.FindAsync(command.DealershipId, previous.AppointmentId, cancellationToken), Replayed: true)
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
        var schedule = await schedules.LoadAsync(dealership, day, policies.Resolve(dealership.AllocationPolicy), cancellationToken);
        var now = clock.GetCurrentInstant();
        var result = schedule.Book(
            new BookingRequest(command.CustomerId, command.VehicleId, serviceType, command.DesiredStartTime), now);

        if (!result.IsBooked)
        {
            return new BookAppointmentResult(Rejection: result.Rejection);
        }

        // 5. Appointment, AppointmentBooked (outbox) and idempotency record commit together.
        await schedules.SaveAsync(schedule, cancellationToken);
        await idempotency.AddAsync(
            new IdempotencyRecord(command.DealershipId, command.IdempotencyKey, requestHash, result.Appointment!.Id, now),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new BookAppointmentResult(await appointments.FindAsync(command.DealershipId, result.Appointment.Id, cancellationToken));
    }

    /// <summary>SHA-256 of the request content (not the key), to tell a retry from a different request.</summary>
    private static string Hash(BookAppointmentCommand c)
    {
        var canonical = string.Join('|',
            c.ServiceTypeId.ToString("N"), c.CustomerId.ToString("N"), c.VehicleId.ToString("N"),
            c.DesiredStartTime.ToUnixTimeTicks().ToString(CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
