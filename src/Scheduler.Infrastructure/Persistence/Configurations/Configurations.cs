using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scheduler.Infrastructure.Persistence.Rows;

namespace Scheduler.Infrastructure.Persistence.Configurations;

internal sealed class DealershipConfiguration : IEntityTypeConfiguration<DealershipRow>
{
    public void Configure(EntityTypeBuilder<DealershipRow> b)
    {
        b.ToTable("dealership");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).IsRequired();
        b.Property(x => x.Timezone).IsRequired();
        b.Property(x => x.OpeningHours).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.AllocationPolicy).IsRequired().HasDefaultValue("BestFit");
    }
}

internal sealed class ServiceTypeConfiguration : IEntityTypeConfiguration<ServiceTypeRow>
{
    public void Configure(EntityTypeBuilder<ServiceTypeRow> b)
    {
        b.ToTable("service_type");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.StandardDuration).HasColumnType("interval");
    }
}

internal sealed class SkillConfiguration : IEntityTypeConfiguration<SkillRow>
{
    public void Configure(EntityTypeBuilder<SkillRow> b)
    {
        b.ToTable("skill");
        b.HasKey(x => x.Code);
        b.Property(x => x.Name).IsRequired();
    }
}

internal sealed class ServiceTypeRequiredSkillConfiguration : IEntityTypeConfiguration<ServiceTypeRequiredSkillRow>
{
    public void Configure(EntityTypeBuilder<ServiceTypeRequiredSkillRow> b)
    {
        b.ToTable("service_type_required_skill");
        b.HasKey(x => new { x.ServiceTypeId, x.SkillCode });
        b.HasOne<ServiceTypeRow>().WithMany().HasForeignKey(x => x.ServiceTypeId);
        b.HasOne<SkillRow>().WithMany().HasForeignKey(x => x.SkillCode);
    }
}

internal sealed class ServiceBayConfiguration : IEntityTypeConfiguration<ServiceBayRow>
{
    public void Configure(EntityTypeBuilder<ServiceBayRow> b)
    {
        b.ToTable("service_bay");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).IsRequired();
        b.HasOne<DealershipRow>().WithMany().HasForeignKey(x => x.DealershipId);
    }
}

internal sealed class ServiceBaySupportedTypeConfiguration : IEntityTypeConfiguration<ServiceBaySupportedTypeRow>
{
    public void Configure(EntityTypeBuilder<ServiceBaySupportedTypeRow> b)
    {
        b.ToTable("service_bay_supported_type");
        b.HasKey(x => new { x.ServiceBayId, x.ServiceTypeId });
        b.HasOne<ServiceBayRow>().WithMany().HasForeignKey(x => x.ServiceBayId);
        b.HasOne<ServiceTypeRow>().WithMany().HasForeignKey(x => x.ServiceTypeId);
    }
}

internal sealed class TechnicianConfiguration : IEntityTypeConfiguration<TechnicianRow>
{
    public void Configure(EntityTypeBuilder<TechnicianRow> b)
    {
        b.ToTable("technician");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).IsRequired();
        b.HasOne<DealershipRow>().WithMany().HasForeignKey(x => x.DealershipId);
    }
}

internal sealed class TechnicianSkillConfiguration : IEntityTypeConfiguration<TechnicianSkillRow>
{
    public void Configure(EntityTypeBuilder<TechnicianSkillRow> b)
    {
        b.ToTable("technician_skill");
        b.HasKey(x => new { x.TechnicianId, x.SkillCode });
        b.HasOne<TechnicianRow>().WithMany().HasForeignKey(x => x.TechnicianId);
        b.HasOne<SkillRow>().WithMany().HasForeignKey(x => x.SkillCode);
    }
}

internal sealed class ShiftConfiguration : IEntityTypeConfiguration<ShiftRow>
{
    public void Configure(EntityTypeBuilder<ShiftRow> b)
    {
        b.ToTable("shift", t => t.HasCheckConstraint("ck_shift_ends_after_start", "ends_at > starts_at"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).UseIdentityAlwaysColumn();
        b.HasOne<TechnicianRow>().WithMany().HasForeignKey(x => x.TechnicianId);
        b.HasIndex(x => new { x.TechnicianId, x.StartsAt });
    }
}

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<CustomerRow>
{
    public void Configure(EntityTypeBuilder<CustomerRow> b)
    {
        b.ToTable("customer");
        b.HasKey(x => x.Id);
        b.HasOne<DealershipRow>().WithMany().HasForeignKey(x => x.DealershipId);
    }
}

internal sealed class VehicleConfiguration : IEntityTypeConfiguration<VehicleRow>
{
    public void Configure(EntityTypeBuilder<VehicleRow> b)
    {
        b.ToTable("vehicle");
        b.HasKey(x => x.Id);
        b.Property(x => x.Vin).IsRequired().HasMaxLength(17);
        b.HasOne<DealershipRow>().WithMany().HasForeignKey(x => x.DealershipId);
        b.HasOne<CustomerRow>().WithMany().HasForeignKey(x => x.CustomerId);
    }
}

internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<AppointmentRow>
{
    public void Configure(EntityTypeBuilder<AppointmentRow> b)
    {
        // No-overlap EXCLUDE constraints (safety net behind the dealership lock) are added in the migration SQL.
        b.ToTable("appointment", t => t.HasCheckConstraint("ck_appointment_end_after_start", "service_end > service_start"));
        b.HasKey(x => x.Id);
        b.HasOne<DealershipRow>().WithMany().HasForeignKey(x => x.DealershipId);
        b.HasOne<CustomerRow>().WithMany().HasForeignKey(x => x.CustomerId);
        b.HasOne<VehicleRow>().WithMany().HasForeignKey(x => x.VehicleId);
        b.HasOne<ServiceTypeRow>().WithMany().HasForeignKey(x => x.ServiceTypeId);
        b.HasOne<ServiceBayRow>().WithMany().HasForeignKey(x => x.ServiceBayId);
        b.HasOne<TechnicianRow>().WithMany().HasForeignKey(x => x.TechnicianId);
        b.HasIndex(x => new { x.DealershipId, x.ServiceStart });
        b.HasIndex(x => new { x.ServiceBayId, x.ServiceStart });
        b.HasIndex(x => new { x.TechnicianId, x.ServiceStart });
        b.HasIndex(x => new { x.VehicleId, x.ServiceStart });
    }
}

internal sealed class IdempotentRequestConfiguration : IEntityTypeConfiguration<IdempotentRequestRow>
{
    public void Configure(EntityTypeBuilder<IdempotentRequestRow> b)
    {
        // Generic across write operations (no foreign key: resource_id may point to any resource type).
        b.ToTable("idempotent_request");
        b.HasKey(x => new { x.DealershipId, x.IdempotencyKey });
        b.Property(x => x.Operation).IsRequired();
        b.Property(x => x.RequestHash).IsRequired();
        b.HasIndex(x => x.ExpiresAt);
    }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessageRow>
{
    public void Configure(EntityTypeBuilder<OutboxMessageRow> b)
    {
        b.ToTable("outbox_message");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).IsRequired();
        b.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        b.HasIndex(x => x.OccurredAt).HasFilter("published_at IS NULL");
    }
}
