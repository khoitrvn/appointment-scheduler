using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using NodaTime;
using Scheduler.Api.Background;
using Scheduler.Api.Endpoints;
using Scheduler.Api.Observability;
using Scheduler.Api.OpenApi;
using Scheduler.Application.Booking;
using Scheduler.Application.Idempotency;
using Scheduler.Infrastructure;
using Scheduler.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability();
builder.Services.AddProblemDetails();
builder.Services.AddSchedulerOpenApi(builder.Environment);
builder.Services.AddInfrastructure(builder.Configuration);

// Composition root: use cases, the allocation strategy and the clock (domain never reads the time itself).
builder.Services.AddSingleton<IClock>(SystemClock.Instance);
builder.Services.AddSingleton<IAllocationPolicyProvider, AllocationPolicyProvider>();
builder.Services.AddScoped<BookAppointmentHandler>();
builder.Services.AddScoped<GetAppointmentHandler>();
builder.Services.AddScoped<PurgeExpiredIdempotentRequestsHandler>();
builder.Services.AddHostedService<IdempotencyCleanupWorker>();

var app = builder.Build();

// Demo convenience (docker compose / local): migrate and seed one dealership. Production runs migrations as a release step.
if (app.Configuration.GetValue<bool>("Database:MigrateAndSeedDemoData"))
{
    await DemoData.MigrateAndSeedAsync(app.Services, app.Services.GetRequiredService<IClock>());
}

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
if (app.Environment.IsDevelopment())
{
    app.MapSchedulerApiReference();
}

// Liveness: process is up. Readiness: PostgreSQL is reachable.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

app.MapAppointmentEndpoints();

await app.RunAsync();

/// <summary>Exposed for WebApplicationFactory in integration tests.</summary>
public partial class Program;
