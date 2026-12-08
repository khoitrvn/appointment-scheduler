using System.Net;
using Scheduler.AcceptanceTests.Harness;
using static Scheduler.AcceptanceTests.Harness.Workshop;

namespace Scheduler.AcceptanceTests.Scenarios;

/// <summary>S-6 / BR-7: no DoubleBooking under concurrent requests, on a real PostgreSQL.</summary>
public sealed class ConcurrencyTests(SchedulerHost host) : AcceptanceTest(host)
{
    private const int Contenders = 10;

    [Fact]
    public async Task S06_Concurrent_requests_for_the_last_allocation_only_one_succeeds()
    {
        // Given exactly one Allocation is left at 14:00 (one bay, one technician)
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var periodic = await Seed.ServiceTypeAsync("PeriodicService", minutes: 90);
        await Seed.BayAsync(shop, "Bay 1", periodic);
        await Seed.TechnicianAsync(shop, "Tech 1", (At("08:00"), At("17:00")));
        var cars = new List<Vehicle>();
        for (var i = 0; i < Contenders; i++)
        {
            cars.Add(await Seed.VehicleAsync(shop));
        }

        // When different vehicles request 14:00 at the same moment
        using var start = new Barrier(Contenders);
        var requests = cars.Select(car => Task.Run(async () =>
        {
            start.SignalAndWait(TestContext.Current.CancellationToken);
            return await Api.BookAsync(shop, periodic, car, At("14:00"));
        }));
        var results = await Task.WhenAll(requests);

        // Then exactly one succeeds; the others get 409 with a real reason, and only one row exists
        Assert.Single(results, r => r.Status == HttpStatusCode.Created);
        Assert.All(results.Where(r => r.Status != HttpStatusCode.Created), r =>
        {
            Assert.Equal(HttpStatusCode.Conflict, r.Status);
            Assert.Contains(r.Reason, new[] { Reasons.NoEligibleBay, Reasons.NoQualifiedTechnician });
        });
        Assert.Equal(1, await Seed.CountAppointmentsAsync(shop));
    }
}
