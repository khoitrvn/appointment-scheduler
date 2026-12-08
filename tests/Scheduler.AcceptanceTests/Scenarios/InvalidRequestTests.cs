using System.Net;
using Scheduler.AcceptanceTests.Harness;
using static Scheduler.AcceptanceTests.Harness.Workshop;

namespace Scheduler.AcceptanceTests.Scenarios;

/// <summary>S-13: unknown references and requests in the past, plus the 400 contract from 02-data-model-va-api.</summary>
public sealed class InvalidRequestTests(SchedulerHost host) : AcceptanceTest(host)
{
    [Fact]
    public async Task S13_Desired_start_in_the_past_is_rejected()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay 1", periodic);
        var past = new DateTimeOffset(2020, 1, 6, 9, 0, 0, TimeSpan.Zero);
        await Seed.TechnicianAsync(shop, "Tech 1", (past.AddHours(-1), past.AddHours(8)));
        var car = await Seed.VehicleAsync(shop);

        var result = await Api.BookAsync(shop, periodic, car, past);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, result.Status);
        Assert.Equal(Reasons.InThePast, result.Reason);
    }

    [Fact]
    public async Task S13_Unknown_service_type_is_not_found()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var car = await Seed.VehicleAsync(shop);

        var result = await Api.BookRawAsync(shop.Id, Guid.NewGuid(), car.CustomerId, car.Id, At("09:00"), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, result.Status);
    }

    [Fact]
    public async Task S13_Unknown_vehicle_or_customer_is_not_found()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        var car = await Seed.VehicleAsync(shop);

        var unknownVehicle = await Api.BookRawAsync(shop.Id, periodic.Id, car.CustomerId, Guid.NewGuid(), At("09:00"), Guid.NewGuid());
        var unknownCustomer = await Api.BookRawAsync(shop.Id, periodic.Id, Guid.NewGuid(), car.Id, At("09:00"), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, unknownVehicle.Status);
        Assert.Equal(HttpStatusCode.NotFound, unknownCustomer.Status);
    }

    [Fact]
    public async Task S13_Vehicle_of_another_dealership_is_not_found()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"), name: "Shop");
        var otherShop = await Seed.DealershipAsync(Open("08:00", "17:00"), name: "Other shop");
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay 1", periodic);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var foreignCar = await Seed.VehicleAsync(otherShop);

        var result = await Api.BookAsync(shop, periodic, foreignCar, At("09:00"));

        Assert.Equal(HttpStatusCode.NotFound, result.Status);
    }

    [Fact]
    public async Task Contract_missing_idempotency_key_is_a_bad_request()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        var car = await Seed.VehicleAsync(shop);

        var result = await Api.BookRawAsync(shop.Id, periodic.Id, car.CustomerId, car.Id, At("09:00"), idempotencyKey: null);

        Assert.Equal(HttpStatusCode.BadRequest, result.Status);
    }
}
