using Schedule.Web.Services;

namespace Schedule.Tests;

public class TimeRangeTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);
    private static DateOnly D(int day) => new(2026, 1, day);

    [Fact]
    public void 同日重疊()
    {
        Assert.True(TimeRange.Overlaps(D(5), T(18), T(20), D(5), T(19), T(21)));
        Assert.True(TimeRange.Overlaps(D(5), T(18), T(20), D(5), T(18, 30), T(19)));   // 包含
    }

    [Fact]
    public void 首尾相接不算重疊()
    {
        Assert.False(TimeRange.Overlaps(D(5), T(18), T(20), D(5), T(20), T(22)));
        Assert.False(TimeRange.Overlaps(D(5), T(20), T(22), D(5), T(18), T(20)));
    }

    [Fact]
    public void 跨夜自己跟自己比()
    {
        Assert.True(TimeRange.Overlaps(D(5), T(22), T(2), D(5), T(23), T(23, 30)));
        Assert.False(TimeRange.Overlaps(D(5), T(22), T(2), D(5), T(18), T(22)));
    }

    [Fact]
    public void 前一天跨夜對隔天凌晨()
    {
        // 5 日 22:00–02:00 延到 6 日凌晨
        Assert.True(TimeRange.Overlaps(D(5), T(22), T(2), D(6), T(1), T(3)));
        Assert.True(TimeRange.Overlaps(D(6), T(1), T(3), D(5), T(22), T(2)));
        Assert.False(TimeRange.Overlaps(D(5), T(22), T(2), D(6), T(2), T(4)));   // 02:00 相接
        Assert.False(TimeRange.Overlaps(D(5), T(22), T(2), D(6), T(8), T(10)));
    }

    [Fact]
    public void 不同天同時段不重疊()
    {
        Assert.False(TimeRange.Overlaps(D(5), T(18), T(20), D(6), T(18), T(20)));
    }

    [Fact]
    public void 時段文字()
    {
        Assert.Equal("18:00–20:00", TimeRange.Text(T(18), T(20)));
    }
}
