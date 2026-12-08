using Scheduler.Domain.Scheduling;

namespace Scheduler.Domain.Tests;

public sealed class BestFitTests
{
    private readonly ScheduleBuilder _shop = new();

    [Fact]
    public void S12_Technician_whose_free_time_is_filled_exactly_is_chosen()
    {
        var diagnostics = ScheduleBuilder.Service("EngineDiagnostics", 60);
        _shop.Bay("Bay 1", diagnostics);
        _shop.Technician("Xavier", "10:00", "11:30");
        var yara = _shop.Technician("Yara", "10:00", "11:00");

        var result = _shop.Build().Book(_shop.Request(diagnostics, "10:00"), ScheduleBuilder.LongAgo);

        Assert.Equal(yara.Id, result.Appointment!.TechnicianId);
    }

    [Fact]
    public void S12_Gaps_are_measured_to_neighbouring_appointments_as_in_the_business_scenario()
    {
        // Business wording: X is busy before 10:00 and from 11:30; Y is free exactly 10:00–11:00.
        var diagnostics = ScheduleBuilder.Service("EngineDiagnostics", 60);
        var bay = _shop.Bay("Bay 1", diagnostics);
        var otherBay = _shop.Bay("Bay 2", ScheduleBuilder.Service("Other", 60));
        var xavier = _shop.Technician("Xavier", "08:00", "17:00");
        var yara = _shop.Technician("Yara", "08:00", "17:00");
        _shop.Existing(otherBay, xavier, "08:00", "10:00");
        _shop.Existing(otherBay, xavier, "11:30", "13:00");
        _shop.Existing(otherBay, yara, "08:00", "10:00");
        _shop.Existing(otherBay, yara, "11:00", "13:00");

        var result = _shop.Build().Book(_shop.Request(diagnostics, "10:00"), ScheduleBuilder.LongAgo);

        Assert.Equal(bay.Id, result.Appointment!.ServiceBayId);
        Assert.Equal(yara.Id, result.Appointment!.TechnicianId);
    }

    [Fact]
    public void Tie_on_gaps_goes_to_the_bay_that_supports_fewer_service_types()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 90);
        var alignment = ScheduleBuilder.Service("WheelAlignment", 60);
        _shop.Bay("Versatile bay", periodic, alignment);
        var simple = _shop.Bay("Simple bay", periodic);
        _shop.Technician("Tom", "08:00", "17:00");

        var result = _shop.Build().Book(_shop.Request(periodic, "09:00"), ScheduleBuilder.LongAgo);

        Assert.Equal(simple.Id, result.Appointment!.ServiceBayId);
    }

    [Fact]
    public void Exact_tie_goes_to_the_technician_with_fewer_hours_booked()
    {
        var periodic = ScheduleBuilder.Service("PeriodicService", 60);
        _shop.Bay("Bay 1", periodic);
        var otherBay = _shop.Bay("Bay 2", ScheduleBuilder.Service("Other", 60));
        var busy = _shop.Technician("Busy", "08:00", "17:00");
        var light = _shop.Technician("Light", "08:00", "17:00");
        // Same gaps around 10:00–11:00 (both busy until 10:00 and from 11:00), but Busy also works 13:00–17:00.
        _shop.Existing(otherBay, busy, "09:00", "10:00");
        _shop.Existing(otherBay, busy, "11:00", "12:00");
        _shop.Existing(otherBay, busy, "13:00", "17:00");
        _shop.Existing(otherBay, light, "09:00", "10:00");
        _shop.Existing(otherBay, light, "11:00", "12:00");

        var result = _shop.Build().Book(_shop.Request(periodic, "10:00"), ScheduleBuilder.LongAgo);

        Assert.Equal(light.Id, result.Appointment!.TechnicianId);
    }
}
