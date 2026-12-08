using System.Globalization;
using System.Text.RegularExpressions;
using Reqnroll;
using Scheduler.AcceptanceTests.Harness;

namespace Scheduler.AcceptanceTests.StepDefinitions;

[Binding]
public sealed partial class GivenSteps(World world)
{
    [Given(@"^the dealership ""([^""]*)"" in ""([^""]*)"" is open from (\d\d:\d\d) to (\d\d:\d\d), Monday to Saturday$")]
    public async Task Dealership(string name, string timezone, string open, string close)
    {
        if (world.Dealerships.Count == 0)
        {
            world.HomeTimeZone = TimeZoneInfo.FindSystemTimeZoneById(timezone);
        }

        world.Dealerships[name] = await world.Seed.DealershipAsync(new OpeningHours(open, close), timezone, name);
    }

    [Given(@"^the dealership ""([^""]*)"" in ""([^""]*)"" is open from (\d\d:\d\d) to (\d\d:\d\d), every day$")]
    public async Task DealershipOpenEveryDay(string name, string timezone, string open, string close)
    {
        if (world.Dealerships.Count == 0)
        {
            world.HomeTimeZone = TimeZoneInfo.FindSystemTimeZoneById(timezone);
        }

        world.Dealerships[name] = await world.Seed.DealershipAsync(
            new OpeningHours(open, close), timezone, name, Enum.GetValues<DayOfWeek>());
    }

    [Given(@"^the day is (\w+ \d+ \w+ \d{4})$")]
    public void TheDayIs(string day) => world.Day = ParseDay(day);

    [Given(@"^the service ""([^""]*)"" takes (\d+) minutes$")]
    public async Task Service(string name, int minutes) =>
        world.Services[name] = await world.Seed.ServiceTypeAsync(World.Code(name), minutes);

    [Given(@"^the service ""([^""]*)"" takes (\d+) minutes and needs the skill ""([^""]*)""$")]
    public async Task ServiceWithSkill(string name, int minutes, string skill) =>
        world.Services[name] = await world.Seed.ServiceTypeAsync(World.Code(name), minutes, World.Code(skill));

    [Given(@"^the service ""([^""]*)"" takes (\d+) minutes and needs the skills ""([^""]*)"" and ""([^""]*)""$")]
    public async Task ServiceWithTwoSkills(string name, int minutes, string skill1, string skill2) =>
        world.Services[name] = await world.Seed.ServiceTypeAsync(World.Code(name), minutes, World.Code(skill1), World.Code(skill2));

    [Given(@"^bay ""([^""]*)"" can do (.+)$")]
    public async Task Bay(string name, string services)
    {
        var supported = Quoted(services).Select(s => world.Services[s]).ToArray();
        world.Bays[name] = await world.Seed.BayAsync(world.Home, name, supported);
    }

    [Given(@"^technician ""([^""]*)"" works from (\d\d:\d\d) to (\d\d:\d\d)$")]
    public async Task Technician(string name, string from, string to) =>
        world.Technicians[name] = await world.Seed.TechnicianAsync(world.Home, name, (world.Local(from), world.Local(to)));

    [Given(@"^technician ""([^""]*)"" works from (\d\d:\d\d) to (\d\d:\d\d) and has the skill ""([^""]*)""$")]
    public async Task TechnicianWithSkill(string name, string from, string to, string skill) =>
        world.Technicians[name] = await world.Seed.TechnicianAsync(
            world.Home, name, (world.Local(from), world.Local(to)), World.Code(skill));

    [Given(@"^customer ""([^""]*)"" owns a car$")]
    public async Task CustomerOwnsCar(string customer) =>
        world.Cars[customer] = await world.Seed.VehicleAsync(world.Home);

    [Given(@"^customer ""([^""]*)"" of ""([^""]*)"" owns a car$")]
    public async Task CustomerOfOtherDealershipOwnsCar(string customer, string dealership) =>
        world.Cars[customer] = await world.Seed.VehicleAsync(world.Dealerships[dealership]);

    [Given(@"^(\d+) customers each own a car$")]
    public async Task Crowd(int count)
    {
        for (var i = 0; i < count; i++)
        {
            world.Crowd.Add(await world.Seed.VehicleAsync(world.Home));
        }
    }

    /// <summary>Someone else's appointment already occupies this bay and technician.</summary>
    [Given(@"^bay ""([^""]*)"" and technician ""([^""]*)"" are already booked from (\d\d:\d\d) to (\d\d:\d\d)$")]
    public async Task BayAndTechnicianBusy(string bay, string technician, string from, string to)
    {
        var someoneElse = await world.Seed.VehicleAsync(world.Home);
        await world.Seed.ExistingAppointmentAsync(
            world.Home, someoneElse, world.Services.Values.First(), world.Bays[bay], world.Technicians[technician],
            world.Local(from), world.Local(to));
    }

    [Given(@"^(\w+)'s car is already booked from (\d\d:\d\d) to (\d\d:\d\d) in ""([^""]*)"" with ""([^""]*)""$")]
    public Task CarBusy(string customer, string from, string to, string bay, string technician) =>
        world.Seed.ExistingAppointmentAsync(
            world.Home, world.Cars[customer], world.Services.Values.First(), world.Bays[bay], world.Technicians[technician],
            world.Local(from), world.Local(to));

    /// <summary>Another dealership with its own bay, technician and an appointment at the given time.</summary>
    [Given(@"^""([^""]*)"" already has an appointment for ""([^""]*)"" from (\d\d:\d\d) to (\d\d:\d\d)$")]
    public async Task OtherDealershipHasAppointment(string dealership, string service, string from, string to)
    {
        var other = world.Dealerships[dealership];
        var bay = await world.Seed.BayAsync(other, "Their bay", world.Services[service]);
        var tech = await world.Seed.TechnicianAsync(other, "Their technician", (world.Local("00:00"), world.Local("23:59")));
        var car = await world.Seed.VehicleAsync(other);
        await world.Seed.ExistingAppointmentAsync(other, car, world.Services[service], bay, tech, world.Local(from), world.Local(to));
    }

    /// <summary>"Given Anna has booked ..." goes through the API, like a real earlier booking.</summary>
    [Given(@"^(\w+) has booked ""([^""]*)"" at (\d\d:\d\d)$")]
    public async Task HasBooked(string customer, string service, string at)
    {
        var answer = await world.Api.BookAsync(world.Home, world.Services[service], world.Cars[customer], world.Local(at));
        Assert.Equal(System.Net.HttpStatusCode.Created, answer.Status);
        world.Answers.Add(answer);
    }

    internal static DateOnly ParseDay(string text) =>
        DateOnly.ParseExact(text, "dddd d MMMM yyyy", CultureInfo.InvariantCulture);

    private static IEnumerable<string> Quoted(string text) =>
        QuotedRegex().Matches(text).Select(m => m.Groups[1].Value);

    [GeneratedRegex(@"""([^""]*)""")]
    private static partial Regex QuotedRegex();
}
