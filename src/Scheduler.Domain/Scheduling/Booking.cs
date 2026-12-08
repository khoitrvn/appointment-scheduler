using NodaTime;

namespace Scheduler.Domain.Scheduling;

/// <summary>What the user asks for: a ServiceType for a Vehicle starting exactly at DesiredStartTime.</summary>
public sealed record BookingRequest(Guid CustomerId, Guid VehicleId, ServiceType ServiceType, Instant DesiredStartTime);

/// <summary>Why a BookingRequest was refused. Codes are part of the API contract.</summary>
public enum RejectionReason
{
    InThePast,
    OutsideOpeningHours,
    VehicleAlreadyBooked,
    NoEligibleBay,
    NoQualifiedTechnician,
}

/// <summary>Outcome of WorkshopSchedule.Book. A refusal is a normal outcome, not an exception.</summary>
public sealed record BookingResult
{
    private BookingResult(Appointment? appointment, RejectionReason? rejection)
    {
        Appointment = appointment;
        Rejection = rejection;
    }

    public Appointment? Appointment { get; }
    public RejectionReason? Rejection { get; }
    public bool IsBooked => Appointment is not null;

    public static BookingResult Booked(Appointment appointment) => new(appointment, null);
    public static BookingResult Rejected(RejectionReason reason) => new(null, reason);
}
