using NodaTime;

namespace Scheduler.Domain.Scheduling;

/// <summary>Confirmed booking: one ServiceBay and one Technician held for the ServiceWindow (core requirement 3).</summary>
public sealed record Appointment(
    Guid Id,
    Guid DealershipId,
    Guid CustomerId,
    Guid VehicleId,
    Guid ServiceTypeId,
    Guid ServiceBayId,
    Guid TechnicianId,
    ServiceWindow ServiceWindow,
    Instant CreatedAt);

/// <summary>Domain event raised when an Appointment is confirmed. Written to the outbox in the same transaction.</summary>
public sealed record AppointmentBooked(
    Guid AppointmentId,
    Guid DealershipId,
    Guid CustomerId,
    Guid VehicleId,
    Guid ServiceTypeId,
    Guid ServiceBayId,
    Guid TechnicianId,
    Instant ServiceStart,
    Instant ServiceEnd,
    Instant OccurredAt);
