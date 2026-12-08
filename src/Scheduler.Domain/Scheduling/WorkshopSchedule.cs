using NodaTime;

namespace Scheduler.Domain.Scheduling;

/// <summary>
/// Aggregate: the workshop schedule of one Dealership on one local day.
/// Holds every booking invariant (BR-1..BR-9). The caller must hold the Dealership lock while
/// loading, booking and saving, so the schedule cannot change underneath it.
/// </summary>
public sealed class WorkshopSchedule
{
    private readonly List<Appointment> _appointments;
    private readonly List<Appointment> _newAppointments = [];
    private readonly List<AppointmentBooked> _events = [];

    public WorkshopSchedule(
        Guid dealershipId,
        LocalDate day,
        DateTimeZone timezone,
        OpeningHours openingHours,
        IReadOnlyList<ServiceBay> serviceBays,
        IReadOnlyList<Technician> technicians,
        IEnumerable<Appointment> appointments,
        IAllocationPolicy allocationPolicy)
    {
        DealershipId = dealershipId;
        Day = day;
        Timezone = timezone;
        OpeningHours = openingHours;
        ServiceBays = serviceBays;
        Technicians = technicians;
        AllocationPolicy = allocationPolicy;
        _appointments = [.. appointments];
    }

    public Guid DealershipId { get; }
    public LocalDate Day { get; }
    public DateTimeZone Timezone { get; }
    public OpeningHours OpeningHours { get; }
    public IReadOnlyList<ServiceBay> ServiceBays { get; }
    public IReadOnlyList<Technician> Technicians { get; }
    public IAllocationPolicy AllocationPolicy { get; }
    public IReadOnlyList<Appointment> Appointments => _appointments;

    /// <summary>Appointments created by this instance and not yet saved.</summary>
    public IReadOnlyList<Appointment> NewAppointments => _newAppointments;

    /// <summary>Events raised by this instance and not yet saved.</summary>
    public IReadOnlyList<AppointmentBooked> Events => _events;

    /// <summary>The local day a DesiredStartTime falls on, which selects the WorkshopSchedule to load.</summary>
    public static LocalDate DayOf(Instant desiredStartTime, DateTimeZone timezone) =>
        desiredStartTime.InZone(timezone).Date;

    public BookingResult Book(BookingRequest request, Instant now)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (DayOf(request.DesiredStartTime, Timezone) != Day)
        {
            throw new InvalidOperationException($"Request for {request.DesiredStartTime} does not belong to schedule of {Day}.");
        }

        var window = ServiceWindow.StartingAt(request.DesiredStartTime, request.ServiceType.StandardDuration);

        if (window.Start < now)
        {
            return BookingResult.Rejected(RejectionReason.InThePast);
        }

        var opening = OpeningHours.WindowOn(Day, Timezone);
        if (opening is not { } openWindow || !openWindow.Contains(window))
        {
            return BookingResult.Rejected(RejectionReason.OutsideOpeningHours);
        }

        if (_appointments.Any(a => a.VehicleId == request.VehicleId && a.ServiceWindow.Overlaps(window)))
        {
            return BookingResult.Rejected(RejectionReason.VehicleAlreadyBooked);
        }

        var bays = ServiceBays
            .Where(b => b.Supports(request.ServiceType) && IsFree(b.Id, a => a.ServiceBayId, window))
            .Select(b => BayCandidate(b, openWindow, window))
            .ToList();
        if (bays.Count == 0)
        {
            return BookingResult.Rejected(RejectionReason.NoEligibleBay);
        }

        var technicians = Technicians
            .Where(t => t.IsQualifiedFor(request.ServiceType) && t.ShiftCovering(window) is not null
                        && IsFree(t.Id, a => a.TechnicianId, window))
            .Select(t => TechnicianCandidate(t, t.ShiftCovering(window)!.Value, window))
            .ToList();
        if (technicians.Count == 0)
        {
            return BookingResult.Rejected(RejectionReason.NoQualifiedTechnician);
        }

        var allocation = AllocationPolicy.Choose(bays, technicians);
        var appointment = new Appointment(
            Guid.NewGuid(), DealershipId, request.CustomerId, request.VehicleId, request.ServiceType.Id,
            allocation.ServiceBay.Id, allocation.Technician.Id, window, now);

        _appointments.Add(appointment);
        _newAppointments.Add(appointment);
        _events.Add(new AppointmentBooked(
            appointment.Id, DealershipId, appointment.CustomerId, appointment.VehicleId, appointment.ServiceTypeId,
            appointment.ServiceBayId, appointment.TechnicianId, window.Start, window.End, now));

        return BookingResult.Booked(appointment);
    }

    private bool IsFree(Guid resourceId, Func<Appointment, Guid> resourceOf, ServiceWindow window) =>
        !_appointments.Any(a => resourceOf(a) == resourceId && a.ServiceWindow.Overlaps(window));

    private Candidate<ServiceBay> BayCandidate(ServiceBay bay, ServiceWindow boundary, ServiceWindow window)
    {
        var (before, after) = Gaps(bay.Id, a => a.ServiceBayId, boundary, window);
        return new Candidate<ServiceBay>(bay, bay.Id, before, after, bay.SupportedServiceTypes.Count, BookedTime(bay.Id, a => a.ServiceBayId));
    }

    private Candidate<Technician> TechnicianCandidate(Technician technician, ServiceWindow shift, ServiceWindow window)
    {
        var (before, after) = Gaps(technician.Id, a => a.TechnicianId, shift, window);
        return new Candidate<Technician>(technician, technician.Id, before, after, technician.Skills.Count, BookedTime(technician.Id, a => a.TechnicianId));
    }

    /// <summary>Free time left before and after the window, up to the neighbouring Appointment or the boundary.</summary>
    private (Duration Before, Duration After) Gaps(Guid resourceId, Func<Appointment, Guid> resourceOf, ServiceWindow boundary, ServiceWindow window)
    {
        var own = _appointments.Where(a => resourceOf(a) == resourceId).Select(a => a.ServiceWindow).ToList();

        var previousEnd = own.Where(w => w.End <= window.Start).Select(w => w.End)
            .Append(boundary.Start).Max();
        var nextStart = own.Where(w => w.Start >= window.End).Select(w => w.Start)
            .Append(boundary.End).Min();

        var before = window.Start - Max(previousEnd, boundary.Start);
        var after = Min(nextStart, boundary.End) - window.End;
        return (Clamp(before), Clamp(after));
    }

    private Duration BookedTime(Guid resourceId, Func<Appointment, Guid> resourceOf) =>
        _appointments.Where(a => resourceOf(a) == resourceId)
            .Aggregate(Duration.Zero, (sum, a) => sum + a.ServiceWindow.Length);

    private static Instant Max(Instant a, Instant b) => a > b ? a : b;
    private static Instant Min(Instant a, Instant b) => a < b ? a : b;
    private static Duration Clamp(Duration d) => d < Duration.Zero ? Duration.Zero : d;
}
