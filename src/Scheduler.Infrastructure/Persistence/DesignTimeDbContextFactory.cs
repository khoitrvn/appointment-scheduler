using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Scheduler.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef migrations add`; never connects.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<SchedulerDbContext>
{
    public SchedulerDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<SchedulerDbContext>()
        .UseNpgsql("Host=localhost;Database=scheduler", npgsql => npgsql.UseNodaTime())
        .UseSnakeCaseNamingConvention()
        .Options);
}
