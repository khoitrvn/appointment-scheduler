using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace Scheduler.AcceptanceTests.Harness;

public sealed record Dealership(Guid Id, string Name);
public sealed record ServiceType(Guid Id, string Code, TimeSpan StandardDuration);
public sealed record ServiceBay(Guid Id, string Name);
public sealed record Technician(Guid Id, string Name);
public sealed record Vehicle(Guid Id, Guid CustomerId, Guid DealershipId);
public sealed record OpeningHours(string Open, string Close);

/// <summary>
/// Arranges the "Given" of a scenario by writing master data straight into the tables defined in
/// docs/design/system-design.md, section 2. This is the ONLY place the acceptance tests know the schema:
/// if the schema evolves, change this file, never the scenarios.
/// </summary>
public sealed class Seed(string connectionString)
{
    /// <summary>Same open–close window on every listed day; days not listed are closed (null in config).</summary>
    public async Task<Dealership> DealershipAsync(
        OpeningHours hours, string timezone = "Europe/London", string name = "Dealership", IReadOnlyCollection<DayOfWeek>? openDays = null)
    {
        openDays ??= [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday];
        var window = new[] { hours.Open, hours.Close };
        var openingHours = JsonSerializer.Serialize(Enum.GetValues<DayOfWeek>().ToDictionary(
            day => day.ToString()[..3],
            day => openDays.Contains(day) ? window : null));

        var dealership = new Dealership(Guid.NewGuid(), name);
        await ExecuteAsync(
            "INSERT INTO dealership (id, name, timezone, opening_hours) VALUES (@id, @name, @tz, @hours)",
            ("id", dealership.Id), ("name", name), ("tz", timezone), ("hours", new Jsonb(openingHours)));
        return dealership;
    }

    public async Task<ServiceType> ServiceTypeAsync(string code, int minutes, params string[] requiredSkills)
    {
        var serviceType = new ServiceType(Guid.NewGuid(), code, TimeSpan.FromMinutes(minutes));
        await ExecuteAsync(
            "INSERT INTO service_type (id, code, standard_duration) VALUES (@id, @code, @duration)",
            ("id", serviceType.Id), ("code", code), ("duration", serviceType.StandardDuration));

        foreach (var skill in requiredSkills)
        {
            await SkillAsync(skill);
            await ExecuteAsync(
                "INSERT INTO service_type_required_skill (service_type_id, skill_code) VALUES (@id, @skill)",
                ("id", serviceType.Id), ("skill", skill));
        }

        return serviceType;
    }

    public async Task<ServiceBay> BayAsync(Dealership dealership, string name, params ServiceType[] supports)
    {
        var bay = new ServiceBay(Guid.NewGuid(), name);
        await ExecuteAsync(
            "INSERT INTO service_bay (id, dealership_id, name) VALUES (@id, @dealership, @name)",
            ("id", bay.Id), ("dealership", dealership.Id), ("name", name));

        foreach (var serviceType in supports)
        {
            await ExecuteAsync(
                "INSERT INTO service_bay_supported_type (service_bay_id, service_type_id) VALUES (@bay, @type)",
                ("bay", bay.Id), ("type", serviceType.Id));
        }

        return bay;
    }

    /// <summary>A Technician with the given Skills and one Shift (UTC instants).</summary>
    public async Task<Technician> TechnicianAsync(
        Dealership dealership, string name, (DateTimeOffset Start, DateTimeOffset End) shift, params string[] skills)
    {
        var technician = new Technician(Guid.NewGuid(), name);
        await ExecuteAsync(
            "INSERT INTO technician (id, dealership_id, name) VALUES (@id, @dealership, @name)",
            ("id", technician.Id), ("dealership", dealership.Id), ("name", name));

        foreach (var skill in skills)
        {
            await SkillAsync(skill);
            await ExecuteAsync(
                "INSERT INTO technician_skill (technician_id, skill_code) VALUES (@id, @skill)",
                ("id", technician.Id), ("skill", skill));
        }

        await ExecuteAsync(
            "INSERT INTO shift (technician_id, starts_at, ends_at) VALUES (@id, @start, @end)",
            ("id", technician.Id), ("start", shift.Start.UtcDateTime), ("end", shift.End.UtcDateTime));

        return technician;
    }

    /// <summary>A Customer owning one Vehicle, both in the Dealership.</summary>
    public async Task<Vehicle> VehicleAsync(Dealership dealership)
    {
        var customerId = Guid.NewGuid();
        var vehicle = new Vehicle(Guid.NewGuid(), customerId, dealership.Id);
        await ExecuteAsync(
            "INSERT INTO customer (id, dealership_id) VALUES (@id, @dealership)",
            ("id", customerId), ("dealership", dealership.Id));
        await ExecuteAsync(
            "INSERT INTO vehicle (id, dealership_id, customer_id, vin) VALUES (@id, @dealership, @customer, @vin)",
            ("id", vehicle.Id), ("dealership", dealership.Id), ("customer", customerId),
            ("vin", vehicle.Id.ToString("N")[..17].ToUpperInvariant()));
        return vehicle;
    }

    /// <summary>An Appointment that already exists on the schedule (written directly, bypassing the API).</summary>
    public Task ExistingAppointmentAsync(
        Dealership dealership, Vehicle vehicle, ServiceType serviceType, ServiceBay bay, Technician technician,
        DateTimeOffset start, DateTimeOffset end) =>
        ExecuteAsync(
            """
            INSERT INTO appointment (id, dealership_id, customer_id, vehicle_id, service_type_id,
                                     service_bay_id, technician_id, service_start, service_end, created_at)
            VALUES (@id, @dealership, @customer, @vehicle, @type, @bay, @tech, @start, @end, now())
            """,
            ("id", Guid.NewGuid()), ("dealership", dealership.Id), ("customer", vehicle.CustomerId),
            ("vehicle", vehicle.Id), ("type", serviceType.Id), ("bay", bay.Id), ("tech", technician.Id),
            ("start", start.UtcDateTime), ("end", end.UtcDateTime));

    public async Task<long> CountAppointmentsAsync(Dealership dealership) =>
        (long)(await ScalarAsync("SELECT count(*) FROM appointment WHERE dealership_id = @d", ("d", dealership.Id)))!;

    /// <summary>[Extension] AppointmentBooked events written to the outbox for an Appointment.</summary>
    public async Task<long> CountAppointmentBookedEventsAsync(Guid appointmentId) =>
        (long)(await ScalarAsync(
            "SELECT count(*) FROM outbox_message WHERE type = 'AppointmentBooked' AND payload::text LIKE @id",
            ("id", $"%{appointmentId}%")))!;

    private async Task SkillAsync(string code) =>
        await ExecuteAsync(
            "INSERT INTO skill (code, name) VALUES (@code, @code) ON CONFLICT (code) DO NOTHING", ("code", code));

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = await CommandAsync(sql, parameters);
        await command.ExecuteNonQueryAsync();
        await command.Connection!.DisposeAsync();
    }

    private async Task<object?> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = await CommandAsync(sql, parameters);
        var result = await command.ExecuteScalarAsync();
        await command.Connection!.DisposeAsync();
        return result;
    }

    private async Task<NpgsqlCommand> CommandAsync(string sql, (string Name, object Value)[] parameters)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(value is Jsonb json
                ? new NpgsqlParameter(name, NpgsqlDbType.Jsonb) { Value = json.Value }
                : new NpgsqlParameter(name, value));
        }

        return command;
    }

    private sealed record Jsonb(string Value);
}
