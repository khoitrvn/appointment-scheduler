using NodaTime;
using Scheduler.Domain.Scheduling;

namespace Scheduler.Application.Abstractions;

/// <summary>One database transaction. Disposing without <see cref="CommitAsync"/> rolls back.</summary>
public interface IUnitOfWork : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}

public interface IUnitOfWorkFactory
{
    Task<IUnitOfWork> BeginAsync(CancellationToken cancellationToken);
}

/// <summary>Dealership settings needed to build its WorkshopSchedule.</summary>
public sealed record DealershipSettings(Guid Id, DateTimeZone Timezone, OpeningHours OpeningHours, string AllocationPolicy);

/// <summary>
/// Serialises bookings of one Dealership: holding the lock means no other booking for that
/// Dealership can read or change its schedule until the transaction ends.
/// </summary>
public interface IDealershipLock
{
    /// <summary>Locks the Dealership for the current transaction; null when it does not exist.</summary>
    Task<DealershipSettings?> AcquireAsync(Guid dealershipId, CancellationToken cancellationToken);
}

/// <summary>Reads master data referenced by a BookingRequest.</summary>
public interface IReferenceDataReader
{
    Task<ServiceType?> FindServiceTypeAsync(Guid serviceTypeId, CancellationToken cancellationToken);
    Task<bool> CustomerExistsAsync(Guid dealershipId, Guid customerId, CancellationToken cancellationToken);
    Task<bool> VehicleExistsAsync(Guid dealershipId, Guid vehicleId, CancellationToken cancellationToken);
}

/// <summary>Loads and saves the WorkshopSchedule aggregate. Reads and writes only.</summary>
public interface IWorkshopScheduleRepository
{
    Task<WorkshopSchedule> LoadAsync(DealershipSettings dealership, LocalDate day, IAllocationPolicy policy, CancellationToken cancellationToken);

    /// <summary>Stages new Appointments and their AppointmentBooked events (outbox) in the current transaction.</summary>
    Task SaveAsync(WorkshopSchedule schedule, CancellationToken cancellationToken);
}

/// <summary>Result of an earlier successful booking, stored per (Dealership, IdempotencyKey).</summary>
public sealed record IdempotencyRecord(Guid DealershipId, Guid IdempotencyKey, string RequestHash, Guid AppointmentId, Instant CreatedAt);

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> FindAsync(Guid dealershipId, Guid idempotencyKey, CancellationToken cancellationToken);
    Task AddAsync(IdempotencyRecord record, CancellationToken cancellationToken);
}

/// <summary>Read model of an Appointment as the API returns it.</summary>
public sealed record AppointmentDetails(
    Guid Id,
    Guid DealershipId,
    Guid CustomerId,
    Guid VehicleId,
    Guid ServiceTypeId,
    string ServiceTypeCode,
    Instant ServiceStart,
    Instant ServiceEnd,
    Guid ServiceBayId,
    string ServiceBayName,
    Guid TechnicianId,
    string TechnicianName,
    Instant CreatedAt);

public interface IAppointmentReader
{
    Task<AppointmentDetails?> FindAsync(Guid dealershipId, Guid appointmentId, CancellationToken cancellationToken);
}
