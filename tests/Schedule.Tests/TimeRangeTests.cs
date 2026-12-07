using Schedule.Web.Services;

namespace Schedule.Tests;

public class TimeRangeTests
{
    private static readonly DateOnly D = new(2026, 12, 7);
    private static TimeOnly T(int h, int m = 0) => new(h, m);

    [Fact]
    public void Overlapping_IsTrue()
        => Assert.True(TimeRange.Overlaps(D, T(12), T(13), D, T(12, 30), T(13, 30)));

    [Fact]
    public void EndToStart_IsNotOverlap()
    {
        Assert.False(TimeRange.Overlaps(D, T(12), T(13), D, T(13), T(14)));
        Assert.False(TimeRange.Overlaps(D, T(13), T(14), D, T(12), T(13)));
    }

    [Fact]
    public void CrossMidnight_EndsNextDay()
    {
        Assert.True(TimeRange.Overlaps(D, T(23), T(1), D.AddDays(1), T(0, 30), T(2)));
        Assert.False(TimeRange.Overlaps(D, T(23), T(1), D.AddDays(1), T(1), T(2)));
    }

    [Fact]
    public void DifferentDays_DoNotOverlap()
        => Assert.False(TimeRange.Overlaps(D, T(12), T(13), D.AddDays(1), T(12), T(13)));

    [Fact]
    public void Contained_IsOverlap()
        => Assert.True(TimeRange.Overlaps(D, T(8), T(17), D, T(12), T(12, 30)));
}
