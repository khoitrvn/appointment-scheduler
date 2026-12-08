using NodaTime;
using Scheduler.Domain.Scheduling;

namespace Scheduler.Domain.Tests;

public sealed class ServiceWindowTests
{
    private static readonly Instant T0 = Instant.FromUtc(2030, 1, 7, 9, 0);

    private static ServiceWindow W(int fromMinutes, int toMinutes) =>
        new(T0 + Duration.FromMinutes(fromMinutes), T0 + Duration.FromMinutes(toMinutes));

    [Fact]
    public void BR03_Touching_windows_do_not_overlap() => Assert.False(W(0, 60).Overlaps(W(60, 120)));

    [Fact]
    public void BR03_One_minute_of_overlap_is_an_overlap() => Assert.True(W(0, 61).Overlaps(W(60, 120)));

    [Fact]
    public void BR03_A_window_inside_another_overlaps() => Assert.True(W(0, 120).Overlaps(W(30, 60)));

    [Fact]
    public void Contains_includes_both_edges() => Assert.True(W(0, 120).Contains(W(0, 120)));

    [Fact]
    public void End_must_be_after_start() => Assert.Throws<ArgumentException>(() => W(60, 60));

    [Fact]
    public void S11_Window_crossing_a_clock_change_keeps_its_real_length()
    {
        // London clocks go forward at 01:00 UTC on 2030-03-31: local 00:30 + 60 min is 02:30 local, still 60 real minutes.
        var start = Instant.FromUtc(2030, 3, 31, 0, 30);
        var window = ServiceWindow.StartingAt(start, Duration.FromMinutes(60));

        Assert.Equal(Duration.FromMinutes(60), window.Length);
        Assert.Equal(new LocalTime(2, 30), window.End.InZone(ScheduleBuilder.London).TimeOfDay);
    }
}
