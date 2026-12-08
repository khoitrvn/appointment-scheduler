using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Scheduler.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Scheduler.AcceptanceTests.Harness;

/// <summary>
/// One PostgreSQL container and one API host for the whole test run (started in <see cref="Hooks"/>).
/// Tests run one at a time; the database is wiped before each test (see <see cref="ResetDatabaseAsync"/>).
/// </summary>
public sealed class SchedulerHost : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public const string ApiKey = "acceptance-test-key";

    public string ConnectionString => _postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();

        // Apply the service's own EF Core migrations, exactly as the app does.
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SchedulerDbContext>().Database.MigrateAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Scheduler", _postgres.GetConnectionString());
        builder.UseSetting("Auth:ApiKeys:0", ApiKey);
    }

    /// <summary>Truncates every table except the migrations history.</summary>
    public async Task ResetDatabaseAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();

        await using var list = new NpgsqlCommand(
            """
            SELECT string_agg(format('%I.%I', schemaname, tablename), ', ')
            FROM pg_tables
            WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory'
            """, connection);
        var tables = await list.ExecuteScalarAsync() as string;
        if (string.IsNullOrEmpty(tables))
        {
            return;
        }

        await using var truncate = new NpgsqlCommand($"TRUNCATE {tables} RESTART IDENTITY CASCADE", connection);
        await truncate.ExecuteNonQueryAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
