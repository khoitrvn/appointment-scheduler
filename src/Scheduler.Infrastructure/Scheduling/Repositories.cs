using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Scheduler.Application.Telemetry;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NodaTime;
using NodaTime.Text;
using Scheduler.Application.Abstractions;
using Scheduler.Domain.Scheduling;
using Scheduler.Infrastructure.Persistence;
using Scheduler.Infrastructure.Persistence.Rows;

namespace Scheduler.Infrastructure.Scheduling;

internal sealed class UnitOfWorkFactory(SchedulerDbContext db) : IUnitOfWorkFactory
{
    public async Task<IUnitOfWork> BeginAsync(CancellationToken cancellationToken) =>
        new UnitOfWork(db, await db.Database.BeginTransactionAsync(cancellationToken));

    private sealed class UnitOfWork(SchedulerDbContext db, IDbContextTransaction transaction) : IUnitOfWork
    {
        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync(); // rolls back if not committed, which releases the lock
            db.ChangeTracker.Clear();
        }
    }
}

/// <summary>Pessimistic lock on the dealership row: the only raw SQL in the service.</summary>
internal sealed partial class DealershipLock(SchedulerDbContext db, ILogger<DealershipLock> logger) : IDealershipLock
{
    /// <summary>Above this, contention inside one Dealership exceeds the design assumption (05-observability alert).</summary>
    private static readonly TimeSpan SlowWait = TimeSpan.FromMilliseconds(100);

    public async Task<DealershipSettings?> AcquireAsync(Guid dealershipId, CancellationToken cancellationToken)
    {
        using var activity = SchedulerTelemetry.ActivitySource.StartActivity("AcquireScheduleLock");
        activity?.SetTag("dealership.id", dealershipId);
        var started = Stopwatch.GetTimestamp();

        var rows = await db.Dealerships
            .FromSql($"SELECT * FROM dealership WHERE id = {dealershipId} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var waited = Stopwatch.GetElapsedTime(started);
        SchedulerTelemetry.LockWait.Record(waited.TotalMilliseconds);
        if (waited > SlowWait)
        {
            LogSlowLock(logger, dealershipId, waited.TotalMilliseconds);
        }

        return rows.SingleOrDefault() is { } row
            ? new DealershipSettings(row.Id, DateTimeZoneProviders.Tzdb[row.Timezone], OpeningHoursJson.Parse(row.OpeningHours), row.AllocationPolicy)
            : null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Waited {LockWaitMs} ms for the lock of dealership {DealershipId}")]
    private static partial void LogSlowLock(ILogger logger, Guid dealershipId, double lockWaitMs);
}

internal sealed class ReferenceDataReader(SchedulerDbContext db) : IReferenceDataReader
{
    public async Task<ServiceType?> FindServiceTypeAsync(Guid serviceTypeId, CancellationToken cancellationToken)
    {
        var row = await db.ServiceTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == serviceTypeId, cancellationToken);
        if (row is null)
        {
            return null;
        }

        var skills = await db.ServiceTypeRequiredSkills.AsNoTracking()
            .Where(x => x.ServiceTypeId == serviceTypeId).Select(x => x.SkillCode).ToListAsync(cancellationToken);
        return new ServiceType(row.Id, row.Code, row.StandardDuration, skills.ToHashSet(StringComparer.Ordinal));
    }

    public Task<bool> CustomerExistsAsync(Guid dealershipId, Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.AnyAsync(x => x.Id == customerId && x.DealershipId == dealershipId, cancellationToken);

    public Task<bool> VehicleExistsAsync(Guid dealershipId, Guid vehicleId, CancellationToken cancellationToken) =>
        db.Vehicles.AnyAsync(x => x.Id == vehicleId && x.DealershipId == dealershipId, cancellationToken);
}

internal sealed class WorkshopScheduleRepository(SchedulerDbContext db) : IWorkshopScheduleRepository
{
    public async Task<WorkshopSchedule> LoadAsync(
        DealershipSettings dealership, LocalDate day, IAllocationPolicy policy, CancellationToken cancellationToken)
    {
        var dayStart = day.AtStartOfDayInZone(dealership.Timezone).ToInstant();
        var dayEnd = day.PlusDays(1).AtStartOfDayInZone(dealership.Timezone).ToInstant();
        var id = dealership.Id;

        var bays = await db.ServiceBays.AsNoTracking().Where(b => b.DealershipId == id).ToListAsync(cancellationToken);
        var supported = await db.ServiceBaySupportedTypes.AsNoTracking()
            .Where(s => db.ServiceBays.Any(b => b.Id == s.ServiceBayId && b.DealershipId == id)).ToListAsync(cancellationToken);

        var technicians = await db.Technicians.AsNoTracking().Where(t => t.DealershipId == id).ToListAsync(cancellationToken);
        var skills = await db.TechnicianSkills.AsNoTracking()
            .Where(s => db.Technicians.Any(t => t.Id == s.TechnicianId && t.DealershipId == id)).ToListAsync(cancellationToken);
        var shifts = await db.Shifts.AsNoTracking()
            .Where(s => s.StartsAt < dayEnd && dayStart < s.EndsAt
                        && db.Technicians.Any(t => t.Id == s.TechnicianId && t.DealershipId == id))
            .ToListAsync(cancellationToken);

        var appointments = await db.Appointments.AsNoTracking()
            .Where(a => a.DealershipId == id && a.ServiceStart < dayEnd && dayStart < a.ServiceEnd)
            .ToListAsync(cancellationToken);

        return new WorkshopSchedule(
            id, day, dealership.Timezone, dealership.OpeningHours,
            bays.Select(b => new ServiceBay(b.Id, b.Name,
                supported.Where(s => s.ServiceBayId == b.Id).Select(s => s.ServiceTypeId).ToHashSet())).ToList(),
            technicians.Select(t => new Technician(t.Id, t.Name,
                skills.Where(s => s.TechnicianId == t.Id).Select(s => s.SkillCode).ToHashSet(StringComparer.Ordinal),
                shifts.Where(s => s.TechnicianId == t.Id).Select(s => new ServiceWindow(s.StartsAt, s.EndsAt)).ToList())).ToList(),
            appointments.Select(ToDomain),
            policy);
    }

    public Task SaveAsync(WorkshopSchedule schedule, CancellationToken cancellationToken)
    {
        foreach (var a in schedule.NewAppointments)
        {
            db.Appointments.Add(new AppointmentRow
            {
                Id = a.Id, DealershipId = a.DealershipId, CustomerId = a.CustomerId, VehicleId = a.VehicleId,
                ServiceTypeId = a.ServiceTypeId, ServiceBayId = a.ServiceBayId, TechnicianId = a.TechnicianId,
                ServiceStart = a.ServiceWindow.Start, ServiceEnd = a.ServiceWindow.End, CreatedAt = a.CreatedAt,
            });
        }

        foreach (var e in schedule.Events)
        {
            db.OutboxMessages.Add(new OutboxMessageRow
            {
                Id = Guid.NewGuid(),
                Type = nameof(AppointmentBooked),
                Payload = JsonSerializer.Serialize(new
                {
                    e.AppointmentId, e.DealershipId, e.CustomerId, e.VehicleId, e.ServiceTypeId, e.ServiceBayId, e.TechnicianId,
                    ServiceStart = InstantPattern.ExtendedIso.Format(e.ServiceStart),
                    ServiceEnd = InstantPattern.ExtendedIso.Format(e.ServiceEnd),
                    OccurredAt = InstantPattern.ExtendedIso.Format(e.OccurredAt),
                }),
                OccurredAt = e.OccurredAt,
            });
        }

        return Task.CompletedTask;
    }

    private static Appointment ToDomain(AppointmentRow r) => new(
        r.Id, r.DealershipId, r.CustomerId, r.VehicleId, r.ServiceTypeId, r.ServiceBayId, r.TechnicianId,
        new ServiceWindow(r.ServiceStart, r.ServiceEnd), r.CreatedAt);
}

internal sealed class IdempotencyStore(SchedulerDbContext db) : IIdempotencyStore
{
    public async Task<IdempotentRequest?> FindAsync(Guid dealershipId, Guid idempotencyKey, CancellationToken cancellationToken)
    {
        var row = await db.IdempotentRequests.AsNoTracking()
            .SingleOrDefaultAsync(x => x.DealershipId == dealershipId && x.IdempotencyKey == idempotencyKey, cancellationToken);
        return row is null
            ? null
            : new IdempotentRequest(row.DealershipId, row.IdempotencyKey, row.Operation, row.RequestHash, row.ResourceId, row.CreatedAt, row.ExpiresAt);
    }

    public Task AddAsync(IdempotentRequest request, CancellationToken cancellationToken)
    {
        db.IdempotentRequests.Add(new IdempotentRequestRow
        {
            DealershipId = request.DealershipId, IdempotencyKey = request.IdempotencyKey, Operation = request.Operation,
            RequestHash = request.RequestHash, ResourceId = request.ResourceId, CreatedAt = request.CreatedAt, ExpiresAt = request.ExpiresAt,
        });
        return Task.CompletedTask;
    }

    public Task RemoveAsync(Guid dealershipId, Guid idempotencyKey, CancellationToken cancellationToken) =>
        db.IdempotentRequests
            .Where(x => x.DealershipId == dealershipId && x.IdempotencyKey == idempotencyKey)
            .ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteExpiredAsync(Instant now, int batchSize, CancellationToken cancellationToken) =>
        db.IdempotentRequests
            .Where(x => x.ExpiresAt <= now)
            .OrderBy(x => x.ExpiresAt)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);
}

internal sealed class AppointmentReader(SchedulerDbContext db) : IAppointmentReader
{
    public Task<AppointmentDetails?> FindAsync(Guid dealershipId, Guid appointmentId, CancellationToken cancellationToken) =>
        (from a in db.Appointments.AsNoTracking()
         join st in db.ServiceTypes on a.ServiceTypeId equals st.Id
         join b in db.ServiceBays on a.ServiceBayId equals b.Id
         join t in db.Technicians on a.TechnicianId equals t.Id
         where a.Id == appointmentId && a.DealershipId == dealershipId
         select new AppointmentDetails(
             a.Id, a.DealershipId, a.CustomerId, a.VehicleId, st.Id, st.Code, a.ServiceStart, a.ServiceEnd,
             b.Id, b.Name, t.Id, t.Name, a.CreatedAt))
        .SingleOrDefaultAsync(cancellationToken);
}
