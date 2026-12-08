using NodaTime;
using NodaTime.Text;
using Scheduler.Domain.Scheduling;

namespace Scheduler.Domain.Tests;

/// <summary>
/// Readable arrangement of a WorkshopSchedule. Times are "HH:mm" local time on <see cref="Day"/>
/// in Europe/London (UTC+0 in January, so local equals UTC unless a test changes the day).
/// </summary>
internal sealed class ScheduleBuilder
{
    public static readonly DateTimeZone London = DateTimeZoneProviders.Tzdb["Europe/London"];
    public static readonly LocalDate Monday = new(2030, 1, 7);
    public static readonly Instant LongAgo = Instant.FromUtc(2020, 1, 1, 0, 0);

    private readonly List<ServiceBay> _bays = [];
    private readonly List<Technician> _technicians = [];
    private readonly List<Appointment> _appointments = [];
    private OpeningHours _openingHours = Weekdays("08:00", "17:00");

    public ScheduleBuilder(LocalDate? day = null) => Day = day ?? Monday;

    public LocalDate Day { get; }
    public Guid DealershipId { get; } = Guid.NewGuid();

    public static OpeningHours Weekdays(string open, string close) => OpeningHours.Create(
        new[] { IsoDayOfWeek.Monday, IsoDayOfWeek.Tuesday, IsoDayOfWeek.Wednesday, IsoDayOfWeek.Thursday, IsoDayOfWeek.Friday, IsoDayOfWeek.Saturday }
            .ToDictionary(d => d, _ => (Time(open), Time(close))));

    public static LocalTime Time(string hhmm) => LocalTimePattern.CreateWithInvariantCulture("HH:mm").Parse(hhmm).Value;

    public static ServiceType Service(string code, int minutes, params string[] skills) =>
        new(Guid.NewGuid(), code, Duration.FromMinutes(minutes), skills.ToHashSet());

    public Instant At(string hhmm) => (Day + Time(hhmm)).InZoneLeniently(London).ToInstant();

    public ServiceWindow Window(string from, string to) => new(At(from), At(to));

    public ScheduleBuilder WithOpeningHours(OpeningHours hours)
    {
        _openingHours = hours;
        return this;
    }

    public ServiceBay Bay(string name, params ServiceType[] supports)
    {
        var bay = new ServiceBay(Guid.NewGuid(), name, supports.Select(s => s.Id).ToHashSet());
        _bays.Add(bay);
        return bay;
    }

    public Technician Technician(string name, string from, string to, params string[] skills)
    {
        var technician = new Technician(Guid.NewGuid(), name, skills.ToHashSet(), [Window(from, to)]);
        _technicians.Add(technician);
        return technician;
    }

    public Appointment Existing(ServiceBay bay, Technician technician, string from, string to, Guid? vehicleId = null)
    {
        var appointment = new Appointment(Guid.NewGuid(), DealershipId, Guid.NewGuid(), vehicleId ?? Guid.NewGuid(),
            Guid.NewGuid(), bay.Id, technician.Id, Window(from, to), LongAgo);
        _appointments.Add(appointment);
        return appointment;
    }

    public WorkshopSchedule Build(IAllocationPolicy? policy = null) =>
        new(DealershipId, Day, London, _openingHours, _bays, _technicians, _appointments, policy ?? new BestFit());

    public BookingRequest Request(ServiceType service, string at, Guid? vehicleId = null) =>
        new(Guid.NewGuid(), vehicleId ?? Guid.NewGuid(), service, At(at));
}
