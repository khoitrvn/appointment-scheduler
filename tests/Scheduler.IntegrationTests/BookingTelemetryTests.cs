using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using Scheduler.Application.Telemetry;
using Scheduler.Infrastructure.Persistence;

namespace Scheduler.IntegrationTests;

/// <summary>
/// The business metrics promised in docs/design/system-design.md, section 5 are emitted by a real booking.
/// Also proves the Development demo seed works, since it books against the demo dealership.
/// </summary>
[Collection(MeterSensitive.Name)]
public sealed class BookingTelemetryTests(SchedulerApiFactory factory) : IClassFixture<SchedulerApiFactory>
{
    [Fact]
    public async Task A_booking_and_its_retry_record_outcome_lock_wait_and_replay()
    {
        var recorded = new ConcurrentBag<(string Instrument, double Value, Dictionary<string, object?> Tags)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == SchedulerTelemetry.Name)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((i, v, tags, _) => recorded.Add((i.Name, v, ToDictionary(tags))));
        listener.SetMeasurementEventCallback<double>((i, v, tags, _) => recorded.Add((i.Name, v, ToDictionary(tags))));
        listener.Start();

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", SchedulerApiFactory.ApiKey);
        var key = Guid.NewGuid().ToString();
        var body = new
        {
            serviceTypeId = DemoData.PeriodicServiceId,
            customerId = DemoData.CustomerId,
            vehicleId = DemoData.VehicleId,
            desiredStartTime = NextWeekdayNineAmLondon(),
        };

        var first = await PostAsync(client, body, key);
        var retry = await PostAsync(client, body, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal(2, recorded.Count(m => m.Instrument == "scheduler.bookings" && Equals(m.Tags["outcome"], "booked")));
        Assert.Equal(2, recorded.Count(m => m.Instrument == "scheduler.lock.wait"));
        Assert.Equal(2, recorded.Count(m => m.Instrument == "scheduler.booking.duration"));
        Assert.Single(recorded, m => m.Instrument == "scheduler.idempotency.replays" && Equals(m.Tags["result"], "replayed"));
        Assert.DoesNotContain(recorded, m => m.Tags.ContainsKey("dealership_id") || m.Tags.ContainsKey("dealership.id"));
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, object body, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/dealerships/{DemoData.DealershipId}/appointments")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>09:00 Europe/London on the next Monday-Friday at least two days ahead (demo shifts cover 60 days).</summary>
    private static DateTimeOffset NextWeekdayNineAmLondon()
    {
        var day = DateTime.UtcNow.Date.AddDays(2);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            day = day.AddDays(1);
        }

        var london = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
        var local = day.AddHours(9);
        return new DateTimeOffset(local, london.GetUtcOffset(local));
    }

    private static Dictionary<string, object?> ToDictionary(ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var result = new Dictionary<string, object?>();
        foreach (var tag in tags)
        {
            result[tag.Key] = tag.Value;
        }

        return result;
    }
}
