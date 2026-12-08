using Reqnroll;

namespace Scheduler.AcceptanceTests.Harness;

[Binding]
public sealed class Hooks
{
    public static SchedulerHost Host { get; private set; } = null!;

    [BeforeTestRun]
    public static async Task StartHostAsync()
    {
        Host = new SchedulerHost();
        await Host.InitializeAsync();
    }

    [AfterTestRun]
    public static async Task StopHostAsync() => await Host.DisposeAsync();

    /// <summary>Every scenario starts from an empty database.</summary>
    [BeforeScenario(Order = 0)]
    public static Task ResetDatabaseAsync() => Host.ResetDatabaseAsync();
}
