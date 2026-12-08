using System.Globalization;

namespace Scheduler.AcceptanceTests.Harness;

/// <summary>
/// State of one scenario: what was seeded (by the names used in the feature files) and what the API answered.
/// Times in feature files are the home dealership's local time on <see cref="Day"/>.
/// </summary>
public sealed class World : IDisposable
{
    private readonly HttpClient _http = Hooks.Host.CreateClient();

    public World()
    {
        Seed = new Seed(Hooks.Host.ConnectionString);
        Api = new SchedulerApi(_http);
    }

    public Seed Seed { get; }
    public SchedulerApi Api { get; }

    /// <summary>Default booking day: Monday 7 January 2030 (London is on UTC+0 in winter).</summary>
    public DateOnly Day { get; set; } = new(2030, 1, 7);

    public Dictionary<string, Dealership> Dealerships { get; } = [];
    public Dealership Home => Dealerships.Values.First();
    public TimeZoneInfo HomeTimeZone { get; set; } = TimeZoneInfo.Utc;

    public Dictionary<string, ServiceType> Services { get; } = [];
    public Dictionary<string, ServiceBay> Bays { get; } = [];
    public Dictionary<string, Technician> Technicians { get; } = [];
    public Dictionary<string, Vehicle> Cars { get; } = [];
    public Dictionary<string, Guid> RequestKeys { get; } = [];
    public List<Vehicle> Crowd { get; } = [];

    public List<ApiResult> Answers { get; } = [];
    public ApiResult LastAnswer => Answers[^1];

    /// <summary>"09:00" on <see cref="Day"/> in the home dealership's time zone, as a UTC instant.</summary>
    public DateTimeOffset Local(string hhmm) => Local(Day, hhmm);

    public DateTimeOffset Local(DateOnly day, string hhmm)
    {
        var local = day.ToDateTime(TimeOnly.Parse(hhmm, CultureInfo.InvariantCulture), DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, HomeTimeZone), TimeSpan.Zero);
    }

    public static string Code(string name) => string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public void Dispose() => _http.Dispose();
}
