using NodaTime;

namespace Scheduler.Infrastructure.Persistence.Rows;

// Persistence model: plain rows mapped by EF Core. The domain model never sees these types;
// repositories translate between rows and domain objects. Tables follow docs/design/system-design.md, section 2.

public sealed class DealershipRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Timezone { get; set; } = "";
    public string OpeningHours { get; set; } = "{}";
    public string AllocationPolicy { get; set; } = "BestFit";
}

public sealed class ServiceTypeRow
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public Duration StandardDuration { get; set; }
}

public sealed class SkillRow
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public sealed class ServiceTypeRequiredSkillRow
{
    public Guid ServiceTypeId { get; set; }
    public string SkillCode { get; set; } = "";
}

public sealed class ServiceBayRow
{
    public Guid Id { get; set; }
    public Guid DealershipId { get; set; }
    public string Name { get; set; } = "";
}

public sealed class ServiceBaySupportedTypeRow
{
    public Guid ServiceBayId { get; set; }
    public Guid ServiceTypeId { get; set; }
}

public sealed class TechnicianRow
{
    public Guid Id { get; set; }
    public Guid DealershipId { get; set; }
    public string Name { get; set; } = "";
}

public sealed class TechnicianSkillRow
{
    public Guid TechnicianId { get; set; }
    public string SkillCode { get; set; } = "";
}

public sealed class ShiftRow
{
    public long Id { get; set; }
    public Guid TechnicianId { get; set; }
    public Instant StartsAt { get; set; }
    public Instant EndsAt { get; set; }
}

public sealed class CustomerRow
{
    public Guid Id { get; set; }
    public Guid DealershipId { get; set; }
}

public sealed class VehicleRow
{
    public Guid Id { get; set; }
    public Guid DealershipId { get; set; }
    public Guid CustomerId { get; set; }
    public string Vin { get; set; } = "";
}

public sealed class AppointmentRow
{
    public Guid Id { get; set; }
    public Guid DealershipId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid VehicleId { get; set; }
    public Guid ServiceTypeId { get; set; }
    public Guid ServiceBayId { get; set; }
    public Guid TechnicianId { get; set; }
    public Instant ServiceStart { get; set; }
    public Instant ServiceEnd { get; set; }
    public Instant CreatedAt { get; set; }
}

public sealed class IdempotentRequestRow
{
    public Guid DealershipId { get; set; }
    public Guid IdempotencyKey { get; set; }
    public string Operation { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public Guid ResourceId { get; set; }
    public Instant CreatedAt { get; set; }
    public Instant ExpiresAt { get; set; }
}

public sealed class OutboxMessageRow
{
    public Guid Id { get; set; }
    public string Type { get; set; } = "";
    public string Payload { get; set; } = "{}";
    public Instant OccurredAt { get; set; }
    public Instant? PublishedAt { get; set; }
}
