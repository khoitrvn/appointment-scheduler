using System.Net;
using Reqnroll;
using Scheduler.AcceptanceTests.Harness;

namespace Scheduler.AcceptanceTests.StepDefinitions;

[Binding]
public sealed class ThenSteps(World world)
{
    /// <summary>Plain-language refusal → HTTP status + RejectionReason (see Features/README.md).</summary>
    private static readonly Dictionary<string, (HttpStatusCode Status, string Reason)> Refusals = new()
    {
        ["no suitable bay is free"] = (HttpStatusCode.Conflict, "NO_ELIGIBLE_BAY"),
        ["no qualified technician is free"] = (HttpStatusCode.Conflict, "NO_QUALIFIED_TECHNICIAN"),
        ["the vehicle is already booked at that time"] = (HttpStatusCode.Conflict, "VEHICLE_ALREADY_BOOKED"),
        ["it is outside opening hours"] = (HttpStatusCode.UnprocessableEntity, "OUTSIDE_OPENING_HOURS"),
        ["the time is in the past"] = (HttpStatusCode.UnprocessableEntity, "IN_THE_PAST"),
        ["the request key was already used for a different booking"] = (HttpStatusCode.UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED"),
    };

    private static readonly string[] RaceLosers = ["NO_ELIGIBLE_BAY", "NO_QUALIFIED_TECHNICIAN"];

    [Then(@"^the booking is confirmed$")]
    public void Confirmed() => Assert.Equal(HttpStatusCode.Created, world.LastAnswer.Status);

    [Then(@"^the first booking is confirmed$")]
    public void FirstConfirmed() => Assert.Equal(HttpStatusCode.Created, world.Answers[0].Status);

    [Then(@"^the booking is confirmed with:$")]
    public void ConfirmedWith(DataTable details)
    {
        Confirmed();
        AssertShows(world.LastAnswer, details);
    }

    [Then(@"^the appointment shows:$")]
    public void Shows(DataTable details)
    {
        Assert.Equal(HttpStatusCode.OK, world.LastAnswer.Status);
        AssertShows(world.LastAnswer, details);
    }

    [Then(@"^the appointment is in ""([^""]*)""$")]
    public void IsInBay(string bay) => Assert.Equal(world.Bays[bay].Id, world.LastAnswer.BayId);

    [Then(@"^the appointment is with ""([^""]*)""$")]
    public void IsWithTechnician(string technician) =>
        Assert.Equal(world.Technicians[technician].Id, world.LastAnswer.TechnicianId);

    [Then(@"^the appointment is saved as (\d\d:\d\d) to (\d\d:\d\d) UTC$")]
    public void SavedAsUtc(string from, string to)
    {
        var day = world.Day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        Assert.Equal(new DateTimeOffset(day + TimeSpan.Parse(from, System.Globalization.CultureInfo.InvariantCulture)), world.LastAnswer.WindowStart.ToUniversalTime());
        Assert.Equal(new DateTimeOffset(day + TimeSpan.Parse(to, System.Globalization.CultureInfo.InvariantCulture)), world.LastAnswer.WindowEnd.ToUniversalTime());
    }

    [Then(@"^the booking is refused because (.+)$")]
    public void Refused(string why) => AssertRefused(world.LastAnswer, why);

    [Then(@"^the second booking is refused because (.+)$")]
    public void SecondRefused(string why) => AssertRefused(world.Answers[1], why);

    [Then(@"^the answer is ""not found""$")]
    public void NotFound() => Assert.Equal(HttpStatusCode.NotFound, world.LastAnswer.Status);

    [Then(@"^the answer is ""not authenticated""$")]
    public void NotAuthenticated() => Assert.Equal(HttpStatusCode.Unauthorized, world.LastAnswer.Status);

    [Then(@"^the answer says where to find the appointment$")]
    public void LocationHeader()
    {
        Assert.NotNull(world.LastAnswer.Location);
        Assert.EndsWith(
            $"/api/v1/dealerships/{world.Home.Id}/appointments/{world.LastAnswer.AppointmentId}",
            world.LastAnswer.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Then(@"^the other booking is refused because (.+)$")]
    public void OtherRefused(string why)
    {
        Assert.Single(world.Answers, a => a.Status == HttpStatusCode.Created);
        AssertRefused(world.Answers.Single(a => a.Status != HttpStatusCode.Created), why);
    }

    [Then(@"^all (\d+) answers show the same confirmed appointment$")]
    public void AllSameAppointment(int count)
    {
        Assert.Equal(count, world.Answers.Count);
        Assert.All(world.Answers, a => Assert.Equal(HttpStatusCode.Created, a.Status));
        Assert.Single(world.Answers.Select(a => a.AppointmentId).Distinct());
    }

    [Then(@"^the answer is ""invalid request""$")]
    public void Invalid() => Assert.Equal(HttpStatusCode.BadRequest, world.LastAnswer.Status);

    [Then(@"^the dealership has (\d+) appointments?$")]
    public async Task AppointmentCount(int count) =>
        Assert.Equal(count, await world.Seed.CountAppointmentsAsync(world.Home));

    [Then(@"^an ""AppointmentBooked"" event is recorded for other systems$")]
    public async Task EventRecorded() =>
        Assert.Equal(1, await world.Seed.CountAppointmentBookedEventsAsync(world.LastAnswer.AppointmentId));

    [Then(@"^both answers show the same appointment$")]
    public void SameAppointment()
    {
        Assert.Equal(HttpStatusCode.Created, world.Answers[0].Status);
        Assert.Equal(HttpStatusCode.Created, world.Answers[1].Status);
        Assert.Equal(world.Answers[0].AppointmentId, world.Answers[1].AppointmentId);
    }

    [Then(@"^the second answer is marked as a repeat$")]
    public void MarkedAsRepeat() => Assert.True(world.Answers[1].Replayed, "Expected header Idempotent-Replayed: true");

    [Then(@"^exactly (\d+) booking is confirmed$")]
    public void ExactlyConfirmed(int count) =>
        Assert.Equal(count, world.Answers.Count(a => a.Status == HttpStatusCode.Created));

    [Then(@"^the other (\d+) are refused because no suitable bay or technician is free$")]
    public void OthersRefused(int count)
    {
        var refused = world.Answers.Where(a => a.Status != HttpStatusCode.Created).ToList();
        Assert.Equal(count, refused.Count);
        Assert.All(refused, a =>
        {
            Assert.Equal(HttpStatusCode.Conflict, a.Status);
            Assert.Contains(a.Reason, RaceLosers);
        });
    }

    private static void AssertRefused(ApiResult answer, string why)
    {
        Assert.True(Refusals.TryGetValue(why, out var expected), $"Unknown refusal wording: '{why}'");
        Assert.Equal(expected.Status, answer.Status);
        Assert.Equal(expected.Reason, answer.Reason);
    }

    private void AssertShows(ApiResult answer, DataTable details)
    {
        var body = answer.Body!.Value;
        foreach (var row in details.Rows)
        {
            var field = row[0];
            var value = row[1];
            switch (field)
            {
                case "customer":
                    Assert.Equal(world.Cars[value].CustomerId, body.GetProperty("customerId").GetGuid());
                    break;
                case "vehicle":
                    Assert.Equal(world.Cars[value.Replace("'s car", string.Empty, StringComparison.Ordinal)].Id, body.GetProperty("vehicleId").GetGuid());
                    break;
                case "service":
                    Assert.Equal(world.Services[value].Id, body.GetProperty("serviceType").GetProperty("id").GetGuid());
                    break;
                case "time":
                    var parts = value.Split(" to ");
                    Assert.Equal(world.Local(parts[0]), answer.WindowStart.ToUniversalTime());
                    Assert.Equal(world.Local(parts[1]), answer.WindowEnd.ToUniversalTime());
                    break;
                case "bay":
                    Assert.Equal(world.Bays[value].Id, answer.BayId);
                    break;
                case "technician":
                    Assert.Equal(world.Technicians[value].Id, answer.TechnicianId);
                    break;
                default:
                    Assert.Fail($"Unknown appointment field '{field}'");
                    break;
            }
        }
    }
}
