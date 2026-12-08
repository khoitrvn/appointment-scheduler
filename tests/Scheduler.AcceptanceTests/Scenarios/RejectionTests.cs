using System.Net;
using Scheduler.AcceptanceTests.Harness;
using static Scheduler.AcceptanceTests.Harness.Workshop;

namespace Scheduler.AcceptanceTests.Scenarios;

/// <summary>Rejections with a RejectionReason: S-2, S-3, S-5, S-8, S-9, S-15.</summary>
public sealed class RejectionTests(SchedulerHost host) : AcceptanceTest(host)
{
    [Fact]
    public async Task S02_No_technician_with_the_required_skills_is_rejected()
    {
        // Given a free bay, but the only technician lacks EV_HighVoltage
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var evService = await Seed.ServiceTypeAsync("EvBatteryCheck", minutes: 60, "EV_HighVoltage");
        await Seed.BayAsync(shop, "Bay 1", evService);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")), "General");
        var car = await Seed.VehicleAsync(shop);

        var result = await Api.BookAsync(shop, evService, car, At("09:00"));

        Assert.Equal(HttpStatusCode.Conflict, result.Status);
        Assert.Equal(Reasons.NoQualifiedTechnician, result.Reason);
        Assert.Equal(0, await Seed.CountAppointmentsAsync(shop));
    }

    [Fact]
    public async Task S03_No_bay_supporting_the_service_type_is_rejected()
    {
        // Given a free qualified technician, but no bay supports WheelAlignment
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var alignment = await Seed.ServiceTypeAsync("WheelAlignment", minutes: 60);
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay 1", periodic);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);

        var result = await Api.BookAsync(shop, alignment, car, At("09:00"));

        Assert.Equal(HttpStatusCode.Conflict, result.Status);
        Assert.Equal(Reasons.NoEligibleBay, result.Reason);
        Assert.Equal(0, await Seed.CountAppointmentsAsync(shop));
    }

    [Fact]
    public async Task S05_Bay_and_technician_must_both_be_free_for_the_whole_window()
    {
        // Given Bay A is free only 09:00–10:00 and Technician X only 10:00–11:00
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var twoHours = await Seed.ServiceTypeAsync("MajorService", minutes: 120, "General");
        var bayA = await Seed.BayAsync(shop, "Bay A", twoHours);
        await Seed.TechnicianAsync(shop, "Technician X", (At("10:00"), At("17:00")), "General");
        var blocker = await Seed.TechnicianAsync(shop, "Unqualified Z", (At("08:00"), At("17:00")));
        var otherCar = await Seed.VehicleAsync(shop);
        await Seed.ExistingAppointmentAsync(shop, otherCar, twoHours, bayA, blocker, At("10:00"), At("11:00"));
        var car = await Seed.VehicleAsync(shop);

        // When a 2-hour service is requested at 09:00
        var result = await Api.BookAsync(shop, twoHours, car, At("09:00"));

        // Then it is rejected: bay is checked first (03-data-flow step 4), and no bay is free for [09:00, 11:00)
        Assert.Equal(HttpStatusCode.Conflict, result.Status);
        Assert.Equal(Reasons.NoEligibleBay, result.Reason);
        Assert.Equal(1, await Seed.CountAppointmentsAsync(shop));
    }

    [Fact]
    public async Task S08_Window_past_closing_time_is_rejected()
    {
        // Given the dealership closes at 17:00
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var twoHours = await Seed.ServiceTypeAsync("MajorService", minutes: 120);
        await Seed.BayAsync(shop, "Bay 1", twoHours);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("19:00")));
        var car = await Seed.VehicleAsync(shop);

        // When a 2-hour service is requested at 16:00
        var result = await Api.BookAsync(shop, twoHours, car, At("16:00"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, result.Status);
        Assert.Equal(Reasons.OutsideOpeningHours, result.Reason);
    }

    [Fact]
    public async Task S09_Technician_whose_shift_ends_mid_window_is_not_qualified()
    {
        // Given the only qualified technician's shift ends at 12:00
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var twoHours = await Seed.ServiceTypeAsync("MajorService", minutes: 120);
        await Seed.BayAsync(shop, "Bay 1", twoHours);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("12:00")));
        var car = await Seed.VehicleAsync(shop);

        // When a 2-hour service is requested at 11:00
        var result = await Api.BookAsync(shop, twoHours, car, At("11:00"));

        Assert.Equal(HttpStatusCode.Conflict, result.Status);
        Assert.Equal(Reasons.NoQualifiedTechnician, result.Reason);
    }

    [Fact]
    public async Task S15_Vehicle_with_an_overlapping_appointment_is_rejected()
    {
        // Given the vehicle already has an Appointment 09:00–10:30, and other bays and technicians are free
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        var bay1 = await Seed.BayAsync(shop, "Bay 1", periodic);
        await Seed.BayAsync(shop, "Bay 2", periodic);
        var tech1 = await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        await Seed.TechnicianAsync(shop, "Tech 2", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);
        await Seed.ExistingAppointmentAsync(shop, car, periodic, bay1, tech1, At("09:00"), At("10:30"));

        // When the same vehicle is booked at 10:00 with a new Idempotency-Key
        var result = await Api.BookAsync(shop, periodic, car, At("10:00"), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, result.Status);
        Assert.Equal(Reasons.VehicleAlreadyBooked, result.Reason);
        Assert.Equal(1, await Seed.CountAppointmentsAsync(shop));
    }
}
