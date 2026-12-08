using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace Scheduler.IntegrationTests;

/// <summary>
/// Boots the real API against a throwaway PostgreSQL container, so locks and constraints
/// behave exactly as in production (no in-memory provider).
/// </summary>
public sealed class SchedulerApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ApiKey = "integration-test-key";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public async ValueTask InitializeAsync() => await _postgres.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Scheduler", _postgres.GetConnectionString());
        builder.UseSetting("Auth:ApiKeys:0", ApiKey);
        builder.UseSetting("Database:MigrateAndSeedDemoData", "true");
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
