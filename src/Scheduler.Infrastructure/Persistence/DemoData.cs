using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using Scheduler.Infrastructure.Persistence.Rows;

namespace Scheduler.Infrastructure.Persistence;

/// <summary>
/// Development only: apply migrations and seed one demo Dealership so http/appointments.http works
/// against `docker compose up`. Master data management is out of scope (brief), so it is seeded.
/// </summary>
public static class DemoData
{
    public static readonly Guid DealershipId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static readonly Guid PeriodicServiceId = Guid.Parse("00000000-0000-0000-0001-000000000001");
    public static readonly Guid EvBatteryCheckId = Guid.Parse("00000000-0000-0000-0001-000000000002");
    public static readonly Guid CustomerId = Guid.Parse("00000000-0000-0000-0002-000000000001");
    public static readonly Guid VehicleId = Guid.Parse("00000000-0000-0000-0003-000000000001");

    private const int ShiftDays = 60;

    public static async Task MigrateAndSeedAsync(IServiceProvider services, IClock clock, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(clock);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
        await db.Database.MigrateAsync(cancellationToken);

        if (await db.Dealerships.AnyAsync(d => d.Id == DealershipId, cancellationToken))
        {
            return;
        }

        const string timezone = "Europe/London";
        db.Dealerships.Add(new DealershipRow
        {
            Id = DealershipId,
            Name = "Riverside Motors (demo)",
            Timezone = timezone,
            OpeningHours = """{"Mon":["08:00","17:00"],"Tue":["08:00","17:00"],"Wed":["08:00","17:00"],"Thu":["08:00","17:00"],"Fri":["08:00","17:00"],"Sat":["08:00","13:00"],"Sun":null}""",
        });
        db.Skills.AddRange(
            new SkillRow { Code = "GENERAL", Name = "General servicing" },
            new SkillRow { Code = "EV_HV", Name = "EV high-voltage" });
        db.ServiceTypes.AddRange(
            new ServiceTypeRow { Id = PeriodicServiceId, Code = "PERIODIC_SERVICE", StandardDuration = Duration.FromMinutes(90) },
            new ServiceTypeRow { Id = EvBatteryCheckId, Code = "EV_BATTERY_CHECK", StandardDuration = Duration.FromMinutes(60) });
        db.ServiceTypeRequiredSkills.AddRange(
            new ServiceTypeRequiredSkillRow { ServiceTypeId = PeriodicServiceId, SkillCode = "GENERAL" },
            new ServiceTypeRequiredSkillRow { ServiceTypeId = EvBatteryCheckId, SkillCode = "EV_HV" });

        var bay1 = Guid.Parse("00000000-0000-0000-0004-000000000001");
        var bay2 = Guid.Parse("00000000-0000-0000-0004-000000000002");
        db.ServiceBays.AddRange(
            new ServiceBayRow { Id = bay1, DealershipId = DealershipId, Name = "Bay 1" },
            new ServiceBayRow { Id = bay2, DealershipId = DealershipId, Name = "Bay 2 (EV)" });
        db.ServiceBaySupportedTypes.AddRange(
            new ServiceBaySupportedTypeRow { ServiceBayId = bay1, ServiceTypeId = PeriodicServiceId },
            new ServiceBaySupportedTypeRow { ServiceBayId = bay2, ServiceTypeId = PeriodicServiceId },
            new ServiceBaySupportedTypeRow { ServiceBayId = bay2, ServiceTypeId = EvBatteryCheckId });

        var tom = Guid.Parse("00000000-0000-0000-0005-000000000001");
        var eva = Guid.Parse("00000000-0000-0000-0005-000000000002");
        db.Technicians.AddRange(
            new TechnicianRow { Id = tom, DealershipId = DealershipId, Name = "Tom" },
            new TechnicianRow { Id = eva, DealershipId = DealershipId, Name = "Eva" });
        db.TechnicianSkills.AddRange(
            new TechnicianSkillRow { TechnicianId = tom, SkillCode = "GENERAL" },
            new TechnicianSkillRow { TechnicianId = eva, SkillCode = "GENERAL" },
            new TechnicianSkillRow { TechnicianId = eva, SkillCode = "EV_HV" });

        // Shifts 08:00-17:00 local for the next days, so demo bookings have someone to work.
        var zone = DateTimeZoneProviders.Tzdb[timezone];
        var today = clock.GetCurrentInstant().InZone(zone).Date;
        for (var i = 0; i < ShiftDays; i++)
        {
            var day = today.PlusDays(i);
            foreach (var technician in new[] { tom, eva })
            {
                db.Shifts.Add(new ShiftRow
                {
                    TechnicianId = technician,
                    StartsAt = day.At(new LocalTime(8, 0)).InZoneLeniently(zone).ToInstant(),
                    EndsAt = day.At(new LocalTime(17, 0)).InZoneLeniently(zone).ToInstant(),
                });
            }
        }

        db.Customers.Add(new CustomerRow { Id = CustomerId, DealershipId = DealershipId });
        db.Vehicles.Add(new VehicleRow { Id = VehicleId, DealershipId = DealershipId, CustomerId = CustomerId, Vin = "WVWZZZ1JZXW000001" });

        await db.SaveChangesAsync(cancellationToken);
    }
}
