using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scheduler.Application.Abstractions;
using Scheduler.Infrastructure.Persistence;
using Scheduler.Infrastructure.Scheduling;

namespace Scheduler.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Scheduler";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Connection string is read at resolve time, not registration time, so the build-time
        // OpenAPI generator can start the app without a database.
        services.AddDbContext<SchedulerDbContext>(options => options
            .UseNpgsql(
                configuration.GetConnectionString(ConnectionStringName)
                    ?? throw new InvalidOperationException($"Missing connection string '{ConnectionStringName}'."),
                npgsql => npgsql.UseNodaTime())
            .UseSnakeCaseNamingConvention());

        services.AddScoped<IUnitOfWorkFactory, UnitOfWorkFactory>();
        services.AddScoped<IDealershipLock, DealershipLock>();
        services.AddScoped<IReferenceDataReader, ReferenceDataReader>();
        services.AddScoped<IWorkshopScheduleRepository, WorkshopScheduleRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<IAppointmentReader, AppointmentReader>();

        services.AddHealthChecks()
            .AddDbContextCheck<SchedulerDbContext>("postgres", tags: ["ready"]);

        return services;
    }
}
