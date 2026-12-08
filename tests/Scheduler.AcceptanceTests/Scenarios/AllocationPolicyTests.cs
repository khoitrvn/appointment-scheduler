using System.Net;
using Scheduler.AcceptanceTests.Harness;
using static Scheduler.AcceptanceTests.Harness.Workshop;

namespace Scheduler.AcceptanceTests.Scenarios;

/// <summary>S-12: BestFit is the default AllocationPolicy.</summary>
public sealed class AllocationPolicyTests(SchedulerHost host) : AcceptanceTest(host)
{
    [Fact]
    public async Task S12_BestFit_picks_the_technician_left_with_no_unusable_gap()
    {
        // Given one bay; X is free 10:00–11:30, Y is free exactly 10:00–11:00
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"));
        var diagnostics = await Seed.ServiceTypeAsync("EngineDiagnostics", minutes: 60);
        await Seed.BayAsync(shop, "Bay 1", diagnostics);
        await Seed.TechnicianAsync(shop, "Technician X", (At("10:00"), At("11:30")));
        var y = await Seed.TechnicianAsync(shop, "Technician Y", (At("10:00"), At("11:00")));
        var car = await Seed.VehicleAsync(shop);

        // When a 60-minute EngineDiagnostics is booked at 10:00
        var result = await Api.BookAsync(shop, diagnostics, car, At("10:00"));

        // Then Y is chosen: Y is filled exactly, X keeps 90 free minutes instead of an unusable 30
        Assert.Equal(HttpStatusCode.Created, result.Status);
        Assert.Equal(y.Id, result.TechnicianId);
    }
}
