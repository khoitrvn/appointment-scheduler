using System.Net;
using Scheduler.AcceptanceTests.Harness;
using static Scheduler.AcceptanceTests.Harness.Workshop;

namespace Scheduler.AcceptanceTests.Scenarios;

/// <summary>
/// S-11: OpeningHours are local time in the Dealership's Timezone (BR-8).
/// On 2030-04-01 London is on BST (UTC+1), so 08:00–17:00 local is 07:00Z–16:00Z.
/// A service that treated opening hours as UTC would get both tests wrong.
/// </summary>
public sealed class TimeZoneTests(SchedulerHost host) : AcceptanceTest(host)
{
    private static DateTimeOffset Utc(string hhmm) => AtUtc(MondayAfterClocksGoForward, hhmm);

    [Fact]
    public async Task S11_Opening_at_08_local_is_07Z_after_clocks_go_forward()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"), London);
        var oneHour = await Seed.ServiceTypeAsync("EngineDiagnostics", minutes: 60);
        await Seed.BayAsync(shop, "Bay 1", oneHour);
        await Seed.TechnicianAsync(shop, "Tech 1", (Utc("06:00"), Utc("18:00")));
        var car = await Seed.VehicleAsync(shop);

        var result = await Api.BookAsync(shop, oneHour, car, Utc("07:00"));

        Assert.Equal(HttpStatusCode.Created, result.Status);
        Assert.Equal(Utc("07:00"), result.WindowStart);
        Assert.Equal(Utc("08:00"), result.WindowEnd);
    }

    [Fact]
    public async Task S11_Closing_at_17_local_is_16Z_after_clocks_go_forward()
    {
        var shop = await Seed.DealershipAsync(Open("08:00", "17:00"), London);
        var oneHour = await Seed.ServiceTypeAsync("EngineDiagnostics", minutes: 60);
        await Seed.BayAsync(shop, "Bay 1", oneHour);
        await Seed.TechnicianAsync(shop, "Tech 1", (Utc("06:00"), Utc("18:00")));
        var car = await Seed.VehicleAsync(shop);

        // 15:30Z–16:30Z is 16:30–17:30 local: past closing
        var result = await Api.BookAsync(shop, oneHour, car, Utc("15:30"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, result.Status);
        Assert.Equal(Reasons.OutsideOpeningHours, result.Reason);
    }
}
