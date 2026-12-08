using Reqnroll;
using Scheduler.AcceptanceTests.Harness;

namespace Scheduler.AcceptanceTests.StepDefinitions;

[Binding]
public sealed class WhenSteps(World world)
{
    [When(@"^(\w+) books ""([^""]*)"" at (\d\d:\d\d)$")]
    public async Task Books(string customer, string service, string at) =>
        world.Answers.Add(await world.Api.BookAsync(world.Home, world.Services[service], world.Cars[customer], world.Local(at)));

    [When(@"^(\w+) books ""([^""]*)"" at (\d\d:\d\d) on (\w+ \d+ \w+ \d{4})$")]
    public async Task BooksOnDay(string customer, string service, string at, string day) =>
        world.Answers.Add(await world.Api.BookAsync(
            world.Home, world.Services[service], world.Cars[customer], world.Local(GivenSteps.ParseDay(day), at)));

    [When(@"^(\w+) books ""([^""]*)"" at (\d\d:\d\d) with request key ""([^""]*)""$")]
    public async Task BooksWithKey(string customer, string service, string at, string keyName)
    {
        if (!world.RequestKeys.TryGetValue(keyName, out var key))
        {
            key = Guid.NewGuid();
            world.RequestKeys[keyName] = key;
        }

        world.Answers.Add(await world.Api.BookAsync(world.Home, world.Services[service], world.Cars[customer], world.Local(at), key));
    }

    [When(@"^(\w+) books ""([^""]*)"" at (\d\d:\d\d) without a request key$")]
    public async Task BooksWithoutKey(string customer, string service, string at)
    {
        var car = world.Cars[customer];
        world.Answers.Add(await world.Api.BookRawAsync(
            world.Home.Id, world.Services[service].Id, car.CustomerId, car.Id, world.Local(at), idempotencyKey: null));
    }

    [When(@"^(\w+) books a service that does not exist at (\d\d:\d\d)$")]
    public async Task BooksUnknownService(string customer, string at)
    {
        var car = world.Cars[customer];
        world.Answers.Add(await world.Api.BookRawAsync(
            world.Home.Id, Guid.NewGuid(), car.CustomerId, car.Id, world.Local(at), Guid.NewGuid()));
    }

    [When(@"^(\w+) books ""([^""]*)"" at (\d\d:\d\d) for a vehicle the dealership does not know$")]
    public async Task BooksUnknownVehicle(string customer, string service, string at)
    {
        var car = world.Cars[customer];
        world.Answers.Add(await world.Api.BookRawAsync(
            world.Home.Id, world.Services[service].Id, car.CustomerId, Guid.NewGuid(), world.Local(at), Guid.NewGuid()));
    }

    [When(@"^an unknown customer books ""([^""]*)"" at (\d\d:\d\d) for (\w+)'s car$")]
    public async Task UnknownCustomerBooks(string service, string at, string owner) =>
        world.Answers.Add(await world.Api.BookRawAsync(
            world.Home.Id, world.Services[service].Id, Guid.NewGuid(), world.Cars[owner].Id, world.Local(at), Guid.NewGuid()));

    [When(@"^all (\d+) customers book ""([^""]*)"" at (\d\d:\d\d) at the same moment$")]
    public async Task CrowdBooksAtOnce(int count, string service, string at)
    {
        Assert.Equal(count, world.Crowd.Count);
        world.Answers.AddRange(await AllAtOnce(world.Crowd
            .Select(car => (Func<Task<ApiResult>>)(() =>
                world.Api.BookAsync(world.Home, world.Services[service], car, world.Local(at))))));
    }

    [When(@"^(\w+) books ""([^""]*)"" at (\d\d:\d\d) without an API key$")]
    public async Task BooksWithoutApiKey(string customer, string service, string at)
    {
        world.Api.ApiKey = null;
        await Books(customer, service, at);
    }

    [When(@"^(\w+) books ""([^""]*)"" at (\d\d:\d\d) with an unknown API key$")]
    public async Task BooksWithUnknownApiKey(string customer, string service, string at)
    {
        world.Api.ApiKey = "not-a-real-key";
        await Books(customer, service, at);
    }

    /// <summary>Two separate booking attempts (different request keys) for the same car, sent together.</summary>
    [When(@"^(\w+)'s car is booked for ""([^""]*)"" at (\d\d:\d\d) twice at the same moment, as two separate bookings$")]
    public async Task SameCarTwiceAtOnce(string customer, string service, string at) =>
        world.Answers.AddRange(await AllAtOnce(Enumerable.Repeat(world.Cars[customer], 2)
            .Select(car => (Func<Task<ApiResult>>)(() =>
                world.Api.BookAsync(world.Home, world.Services[service], car, world.Local(at))))));

    /// <summary>The same booking attempt (same request key) sent several times together, e.g. by an over-eager retry.</summary>
    [When(@"^(\w+)'s booking for ""([^""]*)"" at (\d\d:\d\d) is sent (\d+) times at the same moment with request key ""([^""]*)""$")]
    public async Task SameKeyAtOnce(string customer, string service, string at, int times, string keyName)
    {
        var key = Guid.NewGuid();
        world.RequestKeys[keyName] = key;
        world.Answers.AddRange(await AllAtOnce(Enumerable.Range(0, times)
            .Select(_ => (Func<Task<ApiResult>>)(() =>
                world.Api.BookAsync(world.Home, world.Services[service], world.Cars[customer], world.Local(at), key)))));
    }

    [When(@"^the appointment is looked up$")]
    public async Task LookUp() =>
        world.Answers.Add(await world.Api.GetAsync(world.Home.Id, world.LastAnswer.AppointmentId));

    [When(@"^an appointment that does not exist is looked up$")]
    public async Task LookUpUnknown() =>
        world.Answers.Add(await world.Api.GetAsync(world.Home.Id, Guid.NewGuid()));

    [When(@"^""([^""]*)"" looks up the appointment$")]
    public async Task OtherDealershipLooksUp(string dealership) =>
        world.Answers.Add(await world.Api.GetAsync(world.Dealerships[dealership].Id, world.LastAnswer.AppointmentId));

    /// <summary>Creates every request first, then releases them together through one gate so they hit the API at once.</summary>
    private static async Task<ApiResult[]> AllAtOnce(IEnumerable<Func<Task<ApiResult>>> calls)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = calls.Select(async call =>
        {
            await gate.Task;
            return await call();
        }).ToList();
        gate.SetResult();
        return await Task.WhenAll(running);
    }
}
