using System.Net;
using Scheduler.AcceptanceTests.Harness;
using static Scheduler.AcceptanceTests.Harness.Workshop;

namespace Scheduler.AcceptanceTests.Scenarios;

/// <summary>Safe retries with Idempotency-Key: S-7, S-16 (BR-10).</summary>
public sealed class IdempotencyTests(SchedulerHost host) : AcceptanceTest(host)
{
    [Fact]
    public async Task S07_Retry_with_same_key_returns_the_original_appointment()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay 1", periodic);
        await Seed.BayAsync(shop, "Bay 2", periodic);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        await Seed.TechnicianAsync(shop, "Tech 2", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);
        var key = Guid.NewGuid();

        var first = await Api.BookAsync(shop, periodic, car, At("09:00"), key);
        var retry = await Api.BookAsync(shop, periodic, car, At("09:00"), key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal(HttpStatusCode.Created, retry.Status);
        Assert.True(retry.Replayed, "Replay must carry Idempotent-Replayed: true");
        Assert.Equal(first.AppointmentId, retry.AppointmentId);
        Assert.Equal(1, await Seed.CountAppointmentsAsync(shop));
    }

    [Fact]
    public async Task S16_Same_key_with_a_different_request_is_rejected()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        var diagnostics = await Seed.ServiceTypeAsync("EngineDiagnostics", minutes: 60);
        await Seed.BayAsync(shop, "Bay 1", periodic, diagnostics);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var car = await Seed.VehicleAsync(shop);
        var key = Guid.NewGuid();

        var first = await Api.BookAsync(shop, periodic, car, At("09:00"), key);
        var changed = await Api.BookAsync(shop, diagnostics, car, At("09:00"), key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.Status);
        Assert.Equal(Reasons.IdempotencyKeyReused, changed.Reason);
        Assert.Equal(1, await Seed.CountAppointmentsAsync(shop));
    }
}
