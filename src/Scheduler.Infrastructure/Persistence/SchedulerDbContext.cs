using Microsoft.EntityFrameworkCore;
using Scheduler.Infrastructure.Persistence.Rows;

namespace Scheduler.Infrastructure.Persistence;

/// <summary>Scheduler Service DbContext (database-per-service). Schema per docs/design/system-design.md, section 2.</summary>
public sealed class SchedulerDbContext(DbContextOptions<SchedulerDbContext> options) : DbContext(options)
{
    public DbSet<DealershipRow> Dealerships => Set<DealershipRow>();
    public DbSet<ServiceTypeRow> ServiceTypes => Set<ServiceTypeRow>();
    public DbSet<SkillRow> Skills => Set<SkillRow>();
    public DbSet<ServiceTypeRequiredSkillRow> ServiceTypeRequiredSkills => Set<ServiceTypeRequiredSkillRow>();
    public DbSet<ServiceBayRow> ServiceBays => Set<ServiceBayRow>();
    public DbSet<ServiceBaySupportedTypeRow> ServiceBaySupportedTypes => Set<ServiceBaySupportedTypeRow>();
    public DbSet<TechnicianRow> Technicians => Set<TechnicianRow>();
    public DbSet<TechnicianSkillRow> TechnicianSkills => Set<TechnicianSkillRow>();
    public DbSet<ShiftRow> Shifts => Set<ShiftRow>();
    public DbSet<CustomerRow> Customers => Set<CustomerRow>();
    public DbSet<VehicleRow> Vehicles => Set<VehicleRow>();
    public DbSet<AppointmentRow> Appointments => Set<AppointmentRow>();
    public DbSet<IdempotencyRecordRow> IdempotencyRecords => Set<IdempotencyRecordRow>();
    public DbSet<OutboxMessageRow> OutboxMessages => Set<OutboxMessageRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SchedulerDbContext).Assembly);
    }
}
