using NodaTime;
using Scheduler.Domain.Scheduling;

namespace Scheduler.Domain.Tests;

/// <summary>Booking rules of the WorkshopSchedule aggregate, named after BR-x / S-x.</summary>
public sealed class WorkshopScheduleTests
{
    private readonly ScheduleBuilder _shop = new();
    private static readonly Instant Now = ScheduleBuilder.LongAgo;

    [Fact]
    public void S01_Free_bay_and_technician_give_an_appointment_for_the_whole_standard_duration()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        var bay = _shop.Bay("Bay 1", periodic);
        var tom = _shop.Technician("Tom", "08:00", "17:00");
        var schedule = _shop.Build();
        var request = _shop.Request(periodic, "09:00");

        var result = schedule.Book(request, Now);

        Assert.True(result.IsBooked);
        var appointment = result.Appointment!;
        Assert.Equal(_shop.Window("09:00", "10:30"), appointment.ServiceWindow);
        Assert.Equal((bay.Id, tom.Id), (appointment.ServiceBayId, appointment.TechnicianId));
        Assert.Equal((request.CustomerId, request.VehicleId), (appointment.CustomerId, appointment.VehicleId));
        Assert.Single(schedule.NewAppointments);
        var booked = Assert.Single(schedule.Events);
        Assert.Equal(appointment.Id, booked.AppointmentId);
    }

    [Fact]
    public void BR05_A_start_in_the_past_is_refused()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        _shop.Bay("Bay 1", periodic);
        _shop.Technician("Tom", "08:00", "17:00");

        var result = _shop.Build().Book(_shop.Request(periodic, "09:00"), now: _shop.At("09:01"));

        Assert.Equal(RejectionReason.InThePast, result.Rejection);
    }

    [Theory]
    [InlineData("07:30")] // starts before opening
    [InlineData("16:00")] // S-8: ends after closing
    public void BR04_Window_must_be_inside_opening_hours(string at)
    {
        var twoHours = ScheduleBuilder.Service("MajorService", 120);
        _shop.Bay("Bay 1", twoHours);
        _shop.Technician("Tom", "06:00", "20:00");

        Assert.Equal(RejectionReason.OutsideOpeningHours, _shop.Build().Book(_shop.Request(twoHours, at), Now).Rejection);
    }

    [Fact]
    public void BR04_A_day_closed_in_the_configuration_is_refused()
    {
        var sunday = new ScheduleBuilder(new LocalDate(2030, 1, 13));
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        sunday.Bay("Bay 1", periodic);
        sunday.Technician("Tom", "08:00", "17:00");

        Assert.Equal(RejectionReason.OutsideOpeningHours, sunday.Build().Book(sunday.Request(periodic, "09:00"), Now).Rejection);
    }

    [Fact]
    public void S15_BR09_A_vehicle_cannot_be_in_two_overlapping_appointments()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        var bay1 = _shop.Bay("Bay 1", periodic);
        _shop.Bay("Bay 2", periodic);
        var tom = _shop.Technician("Tom", "08:00", "17:00");
        _shop.Technician("Tina", "08:00", "17:00");
        var car = Guid.NewGuid();
        _shop.Existing(bay1, tom, "09:00", "10:30", vehicleId: car);

        var result = _shop.Build().Book(_shop.Request(periodic, "10:00", car), Now);

        Assert.Equal(RejectionReason.VehicleAlreadyBooked, result.Rejection);
    }

    [Fact]
    public void S03_No_bay_supporting_the_service_type_is_refused()
    {
        var alignment = ScheduleBuilder.Service("WheelAlignment", 60);
        _shop.Bay("Bay 1", ScheduleBuilder.Service("PeriodicService", 90));
        _shop.Technician("Tom", "08:00", "17:00");

        Assert.Equal(RejectionReason.NoEligibleBay, _shop.Build().Book(_shop.Request(alignment, "09:00"), Now).Rejection);
    }

    [Fact]
    public void S04_Only_a_bay_supporting_the_service_type_is_chosen()
    {
        var alignment = ScheduleBuilder.Service("WheelAlignment", 60);
        _shop.Bay("Bay A", ScheduleBuilder.Service("PeriodicService", 90));
        var bayB = _shop.Bay("Bay B", alignment);
        _shop.Technician("Tom", "08:00", "17:00");

        Assert.Equal(bayB.Id, _shop.Build().Book(_shop.Request(alignment, "09:00"), Now).Appointment!.ServiceBayId);
    }

    [Fact]
    public void S05_Bay_free_for_only_part_of_the_window_is_not_eligible()
    {
        var twoHours = ScheduleBuilder.Service("MajorService", 120, "General");
        var bayA = _shop.Bay("Bay A", twoHours);
        _shop.Technician("Xavier", "10:00", "17:00", "General");
        var zoe = _shop.Technician("Zoe", "08:00", "17:00");
        _shop.Existing(bayA, zoe, "10:00", "11:00");

        Assert.Equal(RejectionReason.NoEligibleBay, _shop.Build().Book(_shop.Request(twoHours, "09:00"), Now).Rejection);
    }

    [Fact]
    public void S02_Technician_without_the_required_skill_is_not_qualified()
    {
        var ev = ScheduleBuilder.Service("EvBatteryCheck", 60, "EVHighVoltage");
        _shop.Bay("Bay 1", ev);
        _shop.Technician("Tom", "08:00", "17:00", "General");

        Assert.Equal(RejectionReason.NoQualifiedTechnician, _shop.Build().Book(_shop.Request(ev, "09:00"), Now).Rejection);
    }

    [Fact]
    public void BR02_Technician_needs_every_required_skill_not_just_one()
    {
        var hybrid = ScheduleBuilder.Service("HybridService", 60, "EVHighVoltage", "General");
        _shop.Bay("Bay 1", hybrid);
        _shop.Technician("Tom", "08:00", "17:00", "General");

        Assert.Equal(RejectionReason.NoQualifiedTechnician, _shop.Build().Book(_shop.Request(hybrid, "09:00"), Now).Rejection);
    }

    [Fact]
    public void S09_Technician_whose_shift_ends_mid_window_is_not_qualified()
    {
        var twoHours = ScheduleBuilder.Service("MajorService", 120);
        _shop.Bay("Bay 1", twoHours);
        _shop.Technician("Tom", "08:00", "12:00");

        Assert.Equal(RejectionReason.NoQualifiedTechnician, _shop.Build().Book(_shop.Request(twoHours, "11:00"), Now).Rejection);
    }

    [Fact]
    public void BR01_Technician_busy_with_another_appointment_is_not_available()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        var bay1 = _shop.Bay("Bay 1", periodic);
        _shop.Bay("Bay 2", periodic);
        var tom = _shop.Technician("Tom", "08:00", "17:00");
        _shop.Existing(bay1, tom, "09:00", "10:30");

        Assert.Equal(RejectionReason.NoQualifiedTechnician, _shop.Build().Book(_shop.Request(periodic, "09:30"), Now).Rejection);
    }

    [Fact]
    public void S10_Booking_may_start_exactly_when_the_previous_one_ends()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        var bay = _shop.Bay("Bay 1", periodic);
        var tom = _shop.Technician("Tom", "08:00", "17:00");
        _shop.Existing(bay, tom, "08:30", "10:00");

        Assert.True(_shop.Build().Book(_shop.Request(periodic, "10:00"), Now).IsBooked);
    }

    [Fact]
    public void BR03_One_minute_overlap_with_an_existing_appointment_is_refused()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        var bay = _shop.Bay("Bay 1", periodic);
        var tom = _shop.Technician("Tom", "08:00", "17:00");
        _shop.Existing(bay, tom, "08:30", "10:01");

        Assert.Equal(RejectionReason.NoEligibleBay, _shop.Build().Book(_shop.Request(periodic, "10:00"), Now).Rejection);
    }

    [Fact]
    public void BR07_Second_booking_on_the_same_schedule_sees_the_first()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        _shop.Bay("Bay 1", periodic);
        _shop.Technician("Tom", "08:00", "17:00");
        var schedule = _shop.Build();

        Assert.True(schedule.Book(_shop.Request(periodic, "14:00"), Now).IsBooked);
        Assert.Equal(RejectionReason.NoEligibleBay, schedule.Book(_shop.Request(periodic, "14:00"), Now).Rejection);
    }

    [Fact]
    public void Request_for_another_day_is_a_programming_error()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        var request = new BookingRequest(Guid.NewGuid(), Guid.NewGuid(), periodic, Instant.FromUtc(2030, 1, 8, 9, 0));

        Assert.Throws<InvalidOperationException>(() => _shop.Build().Book(request, Now));
    }
}
