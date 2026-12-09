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

/// <summary>
/// A write request already answered, keyed by (Dealership, IdempotencyKey) as in Stripe's idempotent requests:
/// which operation it was, a hash of its content and the resource it created. A key is kept for
/// <see cref="Retention"/>; after that it is forgotten and may be used again.
/// </summary>
public sealed record IdempotentRequest(
    Guid DealershipId,
    Guid IdempotencyKey,
    string Operation,
    string RequestHash,
    Guid ResourceId,
    Instant CreatedAt,
    Instant ExpiresAt)
{
    /// <summary>Retries happen within minutes or hours; 24 hours matches Stripe.</summary>
    public static readonly Duration Retention = Duration.FromHours(24);

    public bool IsExpiredAt(Instant now) => now >= ExpiresAt;

    /// <summary>Same operation and same content: a retry. Anything else under the same key is a misuse of the key.</summary>
    public bool IsRetryOf(string operation, string requestHash) => Operation == operation && RequestHash == requestHash;
}

public interface IIdempotencyStore
{
    Task<IdempotentRequest?> FindAsync(Guid dealershipId, Guid idempotencyKey, CancellationToken cancellationToken);

    /// <summary>Stages the request in the current transaction.</summary>
    Task AddAsync(IdempotentRequest request, CancellationToken cancellationToken);

    /// <summary>Deletes an expired key inside the current transaction, so the same key can be stored again.</summary>
    Task RemoveAsync(Guid dealershipId, Guid idempotencyKey, CancellationToken cancellationToken);

    /// <summary>Deletes up to <paramref name="batchSize"/> keys expired at <paramref name="now"/>; returns how many.</summary>
    Task<int> DeleteExpiredAsync(Instant now, int batchSize, CancellationToken cancellationToken);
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
