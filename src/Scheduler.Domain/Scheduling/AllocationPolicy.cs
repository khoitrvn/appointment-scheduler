using NodaTime;

namespace Scheduler.Domain.Scheduling;

/// <summary>
/// An eligible ServiceBay or qualified Technician, with the free time it would have left on each
/// side of the ServiceWindow (up to its neighbouring Appointment or the edge of its opening hours / Shift).
/// </summary>
public sealed record Candidate<T>(T Resource, Guid Id, Duration GapBefore, Duration GapAfter, int Versatility, Duration BookedToday)
{
    public Duration TotalGap => GapBefore + GapAfter;
}

/// <summary>A chosen pair of ServiceBay and Technician.</summary>
public sealed record Allocation(ServiceBay ServiceBay, Technician Technician);

/// <summary>Strategy that picks one Allocation among valid candidates (A7). Bay and technician are independent.</summary>
public interface IAllocationPolicy
{
    Allocation Choose(IReadOnlyList<Candidate<ServiceBay>> bays, IReadOnlyList<Candidate<Technician>> technicians);
}

/// <summary>
/// Default policy: keep the schedule from being chopped into unusable fragments.
/// Smallest total gap first; ties go to the bay supporting fewer ServiceTypes (keep versatile bays free),
/// then the technician with fewer hours booked today; finally by id so the result is deterministic.
/// </summary>
public sealed class BestFit : IAllocationPolicy
{
    public Allocation Choose(IReadOnlyList<Candidate<ServiceBay>> bays, IReadOnlyList<Candidate<Technician>> technicians)
    {
        ArgumentNullException.ThrowIfNull(bays);
        ArgumentNullException.ThrowIfNull(technicians);

        var bay = bays
            .OrderBy(c => c.TotalGap)
            .ThenBy(c => c.Versatility)
            .ThenBy(c => c.Id)
            .First();

        var technician = technicians
            .OrderBy(c => c.TotalGap)
            .ThenBy(c => c.BookedToday)
            .ThenBy(c => c.Id)
            .First();

        return new Allocation(bay.Resource, technician.Resource);
    }
}
