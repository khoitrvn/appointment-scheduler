namespace Scheduler.Api.Contracts;

// HTTP contract, per docs/design/system-design.md, section 2.
// These are API-layer DTOs, NOT domain models.

/// <summary>BookingRequest: asks for an Appointment starting exactly at DesiredStartTime.</summary>
public sealed record BookAppointmentRequest(
    Guid ServiceTypeId,
    Guid CustomerId,
    Guid VehicleId,
    DateTimeOffset DesiredStartTime);

public sealed record ServiceTypeSummary(Guid Id, string Code);

public sealed record ServiceWindowDto(DateTimeOffset Start, DateTimeOffset End);

public sealed record ResourceSummary(Guid Id, string Name);

/// <summary>Confirmed Appointment linking Customer, Vehicle, ServiceBay and Technician (core requirement 3).</summary>
public sealed record AppointmentResponse(
    Guid Id,
    Guid DealershipId,
    Guid CustomerId,
    Guid VehicleId,
    ServiceTypeSummary ServiceType,
    ServiceWindowDto ServiceWindow,
    ResourceSummary ServiceBay,
    ResourceSummary Technician,
    DateTimeOffset CreatedAt);
