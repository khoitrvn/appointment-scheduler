using NodaTime;
using Scheduler.Application.Abstractions;

namespace Scheduler.Application.Idempotency;

/// <summary>
/// Housekeeping use case: forget idempotency keys past their retention, in small batches so a large
/// backlog never holds long locks. Expired keys are already ignored when a booking arrives; this only keeps the table small.
/// </summary>
public sealed class PurgeExpiredIdempotentRequestsHandler(IIdempotencyStore store, IClock clock)
{
    public const int BatchSize = 1000;

    /// <summary>Deletes every key expired now; returns how many were deleted.</summary>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetCurrentInstant();
        var total = 0;
        int deleted;
        do
        {
            deleted = await store.DeleteExpiredAsync(now, BatchSize, cancellationToken);
            total += deleted;
        }
        while (deleted == BatchSize && !cancellationToken.IsCancellationRequested);

        return total;
    }
}
