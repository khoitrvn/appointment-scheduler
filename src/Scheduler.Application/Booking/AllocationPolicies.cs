using Scheduler.Domain.Scheduling;

namespace Scheduler.Application.Booking;

/// <summary>Maps a Dealership's configured AllocationPolicy name to the strategy.</summary>
public interface IAllocationPolicyProvider
{
    IAllocationPolicy Resolve(string name);
}

/// <summary>Only BestFit exists today; other policies (PreserveScarceSkills, BalanceLoad) are extensions.</summary>
public sealed class AllocationPolicyProvider : IAllocationPolicyProvider
{
    private static readonly BestFit BestFit = new();

    public IAllocationPolicy Resolve(string name) => name switch
    {
        "BestFit" or "" or null => BestFit,
        _ => throw new InvalidOperationException($"Unknown AllocationPolicy '{name}'."),
    };
}
