using System.Net;
using Scheduler.AcceptanceTests.Harness;
using static Scheduler.AcceptanceTests.Harness.Workshop;

namespace Scheduler.AcceptanceTests.Scenarios;

/// <summary>Successful bookings: S-1, S-4, S-10, S-14.</summary>
public sealed class BookingTests(SchedulerHost host) : AcceptanceTest(host)
{
    [Fact]
    public async Task S01_Bay_and_technician_free_appointment_is_created_and_persisted()
    {
        // Given an eligible bay and a qualified technician free 09:00–11:00
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        var bay = await Seed.BayAsync(shop, "Bay 1", periodic);
        var tech = await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);

        // When a 90-minute service is requested at 09:00
        var result = await Api.BookAsync(shop, periodic, car, At("09:00"));

        // Then an Appointment links customer, vehicle, bay and technician for [09:00, 10:30)
        Assert.Equal(HttpStatusCode.Created, result.Status);
        Assert.NotNull(result.Location);
        var body = result.Body!.Value;
        Assert.Equal(shop.Id, body.GetProperty("dealershipId").GetGuid());
        Assert.Equal(car.CustomerId, body.GetProperty("customerId").GetGuid());
        Assert.Equal(car.Id, body.GetProperty("vehicleId").GetGuid());
        Assert.Equal(periodic.Id, body.GetProperty("serviceType").GetProperty("id").GetGuid());
        Assert.Equal(bay.Id, result.BayId);
        Assert.Equal(tech.Id, result.TechnicianId);
        Assert.Equal(At("09:00"), result.WindowStart);
        Assert.Equal(At("10:30"), result.WindowEnd);

        // and it is persisted (core requirement 3)
        Assert.Equal(1, await Seed.CountAppointmentsAsync(shop));
    }

    [Fact]
    public async Task S01_Booking_records_AppointmentBooked_in_the_outbox()
    {
        // [Extension] Event is not in the brief; kept so other systems (reminders, DMS) can react.
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay 1", periodic);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);

        var result = await Api.BookAsync(shop, periodic, car, At("09:00"));

        Assert.Equal(HttpStatusCode.Created, result.Status);
        Assert.Equal(1, await Seed.CountAppointmentBookedEventsAsync(result.AppointmentId));
    }

    [Fact]
    public async Task S04_Only_a_bay_that_supports_the_service_type_is_chosen()
    {
        // Given Bay A does not support WheelAlignment and Bay B does
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var alignment = await Seed.ServiceTypeAsync("WheelAlignment", minutes: 60);
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay A", periodic);
        var bayB = await Seed.BayAsync(shop, "Bay B", alignment);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);

        // When WheelAlignment is booked
        var result = await Api.BookAsync(shop, alignment, car, At("09:00"));

        // Then only Bay B can be chosen
        Assert.Equal(HttpStatusCode.Created, result.Status);
        Assert.Equal(bayB.Id, result.BayId);
    }

    [Fact]
    public async Task S10_Window_touching_an_existing_appointment_is_accepted()
    {
        // Given the only bay and technician have an Appointment ending exactly at 10:00
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        var bay = await Seed.BayAsync(shop, "Bay 1", periodic);
        var tech = await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var earlierCar = await Seed.VehicleAsync(shop);
        await Seed.ExistingAppointmentAsync(shop, earlierCar, periodic, bay, tech, At("08:30"), At("10:00"));
        var car = await Seed.VehicleAsync(shop);

        // When a booking starts at 10:00
        var result = await Api.BookAsync(shop, periodic, car, At("10:00"));

        // Then it is accepted: [08:30, 10:00) and [10:00, 11:30) do not overlap (BR-3)
        Assert.Equal(HttpStatusCode.Created, result.Status);
        Assert.Equal(bay.Id, result.BayId);
        Assert.Equal(tech.Id, result.TechnicianId);
    }

    [Fact]
    public async Task S14_Created_appointment_can_be_read_back_by_id()
    {
        // Given an Appointment was created
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay 1", periodic);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);
        var created = await Api.BookAsync(shop, periodic, car, At("09:00"));
        Assert.Equal(HttpStatusCode.Created, created.Status);

        // When it is read by id
        var read = await Api.GetAsync(shop.Id, created.AppointmentId);

        // Then customer, vehicle, service type, window, bay and technician match what was booked
        Assert.Equal(HttpStatusCode.OK, read.Status);
        Assert.Equal(created.AppointmentId, read.AppointmentId);
        Assert.Equal(car.CustomerId, read.Body!.Value.GetProperty("customerId").GetGuid());
        Assert.Equal(car.Id, read.Body!.Value.GetProperty("vehicleId").GetGuid());
        Assert.Equal(periodic.Id, read.Body!.Value.GetProperty("serviceType").GetProperty("id").GetGuid());
        Assert.Equal(created.WindowStart, read.WindowStart);
        Assert.Equal(created.WindowEnd, read.WindowEnd);
        Assert.Equal(created.BayId, read.BayId);
        Assert.Equal(created.TechnicianId, read.TechnicianId);
    }

    [Fact]
    public async Task S14_Unknown_or_other_dealerships_appointment_is_not_found()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"), name: "Shop");
        var otherShop = await Seed.DealershipAsync(Open("08:00", "17:00"), name: "Other shop");
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay 1", periodic);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);
        var created = await Api.BookAsync(shop, periodic, car, At("09:00"));
        Assert.Equal(HttpStatusCode.Created, created.Status);

        Assert.Equal(HttpStatusCode.NotFound, (await Api.GetAsync(shop.Id, Guid.NewGuid())).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Api.GetAsync(otherShop.Id, created.AppointmentId)).Status);
    }
}
