using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using Scheduler.Application.Booking;
using Scheduler.Application.Idempotency;
using Scheduler.Infrastructure.Persistence;
using Scheduler.Infrastructure.Persistence.Rows;

namespace Scheduler.IntegrationTests;

/// <summary>
/// Idempotency keys are kept for a retention period (24 h), then forgotten: ignored by a new booking
/// and deleted by the housekeeping purge. Runs on real PostgreSQL.
/// </summary>
[Collection(MeterSensitive.Name)]
public sealed class IdempotencyRetentionTests(SchedulerApiFactory factory) : IClassFixture<SchedulerApiFactory>
{
    [Fact]
    public async Task Purge_deletes_expired_keys_and_keeps_live_ones()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = SystemClock.Instance.GetCurrentInstant();
        var expired = await InsertAsync(Guid.NewGuid(), now - Duration.FromMinutes(1), ct);
        var live = await InsertAsync(Guid.NewGuid(), now + Duration.FromHours(1), ct);

        await using var scope = factory.Services.CreateAsyncScope();
        var deleted = await scope.ServiceProvider.GetRequiredService<PurgeExpiredIdempotentRequestsHandler>().HandleAsync(ct);

        Assert.True(deleted >= 1);
        var db = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
        var keys = await db.IdempotentRequests.Select(x => x.IdempotencyKey).ToListAsync(ct);
        Assert.DoesNotContain(expired, keys);
        Assert.Contains(live, keys);
    }

    [Fact]
    public async Task An_expired_key_is_forgotten_and_the_request_is_booked_as_new()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = await InsertAsync(Guid.NewGuid(), SystemClock.Instance.GetCurrentInstant() - Duration.FromMinutes(1), ct);

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", SchedulerApiFactory.ApiKey);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/dealerships/{DemoData.DealershipId}/appointments")
        {
            Content = JsonContent.Create(new
            {
                serviceTypeId = DemoData.PeriodicServiceId,
                customerId = DemoData.CustomerId,
                vehicleId = DemoData.VehicleId,
                desiredStartTime = NextWeekdayNineAmLondon(),
            }),
        };
        request.Headers.Add("Idempotency-Key", key.ToString());

        using var response = await client.SendAsync(request, ct);

        // The stale key belonged to another request; a live key would answer 422 IDEMPOTENCY_KEY_REUSED.
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False(response.Headers.Contains("Idempotent-Replayed"));
        await using var scope = factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<SchedulerDbContext>().IdempotentRequests
            .SingleAsync(x => x.IdempotencyKey == key, ct);
        Assert.Equal(BookAppointmentHandler.Operation, stored.Operation);
        Assert.True(stored.ExpiresAt > SystemClock.Instance.GetCurrentInstant());
    }

    private async Task<Guid> InsertAsync(Guid key, Instant expiresAt, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
        db.IdempotentRequests.Add(new IdempotentRequestRow
        {
            DealershipId = DemoData.DealershipId,
            IdempotencyKey = key,
            Operation = BookAppointmentHandler.Operation,
            RequestHash = "a-different-request",
            ResourceId = Guid.NewGuid(),
            CreatedAt = expiresAt - Duration.FromHours(24),
            ExpiresAt = expiresAt,
        });
        await db.SaveChangesAsync(ct);
        return key;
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
}
