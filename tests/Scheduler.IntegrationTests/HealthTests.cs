using System.Net;

namespace Scheduler.IntegrationTests;

/// <summary>Smoke test for the skeleton: API starts and reaches a real PostgreSQL.</summary>
public sealed class HealthTests(SchedulerApiFactory factory) : IClassFixture<SchedulerApiFactory>
{
    [Fact]
    public async Task Ready_endpoint_reports_healthy_when_database_is_reachable()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
