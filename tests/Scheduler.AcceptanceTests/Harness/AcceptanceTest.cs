namespace Scheduler.AcceptanceTests.Harness;

/// <summary>Base class: clean database before each test, plus Seed (Given) and Api (When).</summary>
public abstract class AcceptanceTest : IAsyncLifetime
{
    private readonly SchedulerHost _host;
    private readonly HttpClient _http;

    protected AcceptanceTest(SchedulerHost host)
    {
        _host = host;
        _http = host.CreateClient();
        Seed = new Seed(host.ConnectionString);
        Api = new SchedulerApi(_http);
    }

    protected Seed Seed { get; }

    protected SchedulerApi Api { get; }

    public async ValueTask InitializeAsync() => await _host.ResetDatabaseAsync();

    public ValueTask DisposeAsync()
    {
        _http.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
