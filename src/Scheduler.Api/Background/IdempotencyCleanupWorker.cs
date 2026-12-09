using Scheduler.Application.Idempotency;

namespace Scheduler.Api.Background;

/// <summary>
/// Runs the purge of expired idempotency keys on a timer (default hourly, <c>Idempotency:CleanupInterval</c>).
/// Each replica may run it: the delete is idempotent and batched, so overlapping runs are harmless.
/// </summary>
internal sealed partial class IdempotencyCleanupWorker(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<IdempotencyCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = configuration.GetValue("Idempotency:CleanupInterval", TimeSpan.FromHours(1));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var deleted = await scope.ServiceProvider.GetRequiredService<PurgeExpiredIdempotentRequestsHandler>().HandleAsync(stoppingToken);
                if (deleted > 0)
                {
                    LogPurged(logger, deleted);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Housekeeping must never take the service down; the next tick retries.
                LogFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Purged {Deleted} expired idempotency keys")]
    private static partial void LogPurged(ILogger logger, int deleted);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Purging expired idempotency keys failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
