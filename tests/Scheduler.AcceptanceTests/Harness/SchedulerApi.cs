using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scheduler.AcceptanceTests.Harness;

/// <summary>Outcome of one HTTP call, shaped for assertions.</summary>
public sealed record ApiResult(HttpStatusCode Status, JsonElement? Body, string? Reason, bool Replayed, Uri? Location)
{
    public Guid AppointmentId => Body!.Value.GetProperty("id").GetGuid();
    public Guid BayId => Body!.Value.GetProperty("serviceBay").GetProperty("id").GetGuid();
    public Guid TechnicianId => Body!.Value.GetProperty("technician").GetProperty("id").GetGuid();
    public DateTimeOffset WindowStart => Body!.Value.GetProperty("serviceWindow").GetProperty("start").GetDateTimeOffset();
    public DateTimeOffset WindowEnd => Body!.Value.GetProperty("serviceWindow").GetProperty("end").GetDateTimeOffset();
}

/// <summary>
/// Thin client over the public contract (docs/api/scheduler-api.json). Authentication is added here
/// once API keys exist, so scenarios stay unchanged.
/// </summary>
public sealed class SchedulerApi(HttpClient http)
{
    public Task<ApiResult> BookAsync(
        Dealership dealership, ServiceType serviceType, Vehicle vehicle, DateTimeOffset desiredStartTime,
        Guid? idempotencyKey = null) =>
        BookRawAsync(dealership.Id, serviceType.Id, vehicle.CustomerId, vehicle.Id, desiredStartTime, idempotencyKey ?? Guid.NewGuid());

    public async Task<ApiResult> BookRawAsync(
        Guid dealershipId, Guid serviceTypeId, Guid customerId, Guid vehicleId, DateTimeOffset desiredStartTime,
        Guid? idempotencyKey)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/dealerships/{dealershipId}/appointments")
        {
            Content = JsonContent.Create(new { serviceTypeId, customerId, vehicleId, desiredStartTime }),
        };
        if (idempotencyKey is { } key)
        {
            request.Headers.Add("Idempotency-Key", key.ToString());
        }

        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        return await ToResultAsync(response);
    }

    public async Task<ApiResult> GetAsync(Guid dealershipId, Guid appointmentId)
    {
        using var response = await http.GetAsync(
            new Uri($"/api/v1/dealerships/{dealershipId}/appointments/{appointmentId}", UriKind.Relative),
            TestContext.Current.CancellationToken);
        return await ToResultAsync(response);
    }

    private static async Task<ApiResult> ToResultAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        JsonElement? body = string.IsNullOrWhiteSpace(text) ? null : JsonDocument.Parse(text).RootElement.Clone();
        var reason = body is { ValueKind: JsonValueKind.Object } b && b.TryGetProperty("reason", out var r) ? r.GetString() : null;
        var replayed = response.Headers.TryGetValues("Idempotent-Replayed", out var values) && values.Contains("true");
        return new ApiResult(response.StatusCode, body, reason, replayed, response.Headers.Location);
    }
}
