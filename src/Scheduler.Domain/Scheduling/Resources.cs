using NodaTime;

namespace Scheduler.Domain.Scheduling;

/// <summary>Kind of work with a StandardDuration and the Skills a Technician needs for it.</summary>
public sealed record ServiceType(Guid Id, string Code, Duration StandardDuration, IReadOnlySet<string> RequiredSkills);

/// <summary>A physical bay that can do its SupportedServiceTypes.</summary>
public sealed record ServiceBay(Guid Id, string Name, IReadOnlySet<Guid> SupportedServiceTypes)
{
    public bool Supports(ServiceType serviceType) => SupportedServiceTypes.Contains(serviceType.Id);
}

/// <summary>A Technician with Skills and the Shifts they work (UTC instants).</summary>
public sealed record Technician(Guid Id, string Name, IReadOnlySet<string> Skills, IReadOnlyList<ServiceWindow> Shifts)
{
    /// <summary>Has every RequiredSkill, not just one (BR-2).</summary>
    public bool IsQualifiedFor(ServiceType serviceType) => serviceType.RequiredSkills.IsSubsetOf(Skills);

    /// <summary>The Shift that covers the whole window, if any (BR-4).</summary>
    public ServiceWindow? ShiftCovering(ServiceWindow window) =>
        Shifts.Where(s => s.Contains(window)).Cast<ServiceWindow?>().FirstOrDefault();
}
