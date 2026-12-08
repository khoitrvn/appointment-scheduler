using NodaTime;
using Scheduler.Domain.Scheduling;
using static Scheduler.Domain.Tests.ScheduleBuilder;

namespace Scheduler.Domain.Tests;

public sealed class OpeningHoursTests
{
    [Fact]
    public void BR08_Opening_hours_are_local_time_converted_with_the_dealership_timezone()
    {
        var hours = Weekdays("08:00", "17:00");

        var winter = hours.WindowOn(new LocalDate(2030, 1, 7), London)!.Value;
        var summer = hours.WindowOn(new LocalDate(2030, 4, 1), London)!.Value;

        Assert.Equal(Instant.FromUtc(2030, 1, 7, 8, 0), winter.Start);
        Assert.Equal(Instant.FromUtc(2030, 4, 1, 7, 0), summer.Start);
        Assert.Equal(Instant.FromUtc(2030, 4, 1, 16, 0), summer.End);
    }

    [Fact]
    public void A_day_without_hours_in_the_configuration_is_closed()
    {
        Assert.Null(Weekdays("08:00", "17:00").WindowOn(new LocalDate(2030, 1, 13), London));
    }

    [Fact]
    public void Sunday_is_open_when_configured()
    {
        var everyDay = OpeningHours.Create(Enum.GetValues<IsoDayOfWeek>().Where(d => d != IsoDayOfWeek.None)
            .ToDictionary(d => d, _ => (Time("08:00"), Time("17:00"))));

        Assert.NotNull(everyDay.WindowOn(new LocalDate(2030, 1, 13), London));
    }

    [Fact]
    public void Closing_time_must_be_after_opening_time()
    {
        Assert.Throws<ArgumentException>(() => OpeningHours.Create(
            new Dictionary<IsoDayOfWeek, (LocalTime, LocalTime)> { [IsoDayOfWeek.Monday] = (Time("17:00"), Time("08:00")) }));
    }
}
