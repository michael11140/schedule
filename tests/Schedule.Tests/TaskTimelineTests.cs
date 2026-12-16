using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>班別用虛構的 DAY（08:00–17:30）與 NIGHT（20:00–05:00）。</summary>
public class TaskTimelineTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);

    private static readonly ShiftType Day = new() { Code = "DAY", AttendStart = T(8), AttendEnd = T(17, 30) };
    private static readonly ShiftType Night = new() { Code = "NIGHT", AttendStart = T(20), AttendEnd = T(5) };

    [Fact]
    public void Hours_StartAtAttendStart_PartialHourCounts()
    {
        Assert.Equal(10, TaskTimeline.HourCount(Day));   // 9.5 小時 → 10 格
        Assert.Equal(T(8), TaskTimeline.Hours(Day)[0]);
        Assert.Equal(T(17), TaskTimeline.Hours(Day)[^1]);
    }

    [Fact]
    public void Hours_NightShiftWrapsMidnight()
    {
        var hours = TaskTimeline.Hours(Night);
        Assert.Equal(9, hours.Count);
        Assert.Equal(T(0), hours[4]);
        Assert.Equal(T(4), hours[^1]);
    }

    [Fact]
    public void Span_BlankTimes_IsWholeShift()
    {
        Assert.Equal(new TimeSpanOnShift(8 * 60, 17 * 60 + 30), TaskTimeline.Span(Day, null, null));
    }

    [Fact]
    public void Span_NightShiftAfterMidnight_IsNextDay()
    {
        Assert.Equal(new TimeSpanOnShift(25 * 60, 27 * 60), TaskTimeline.Span(Night, T(1), T(3)));
        Assert.Equal(new TimeSpanOnShift(23 * 60, 26 * 60), TaskTimeline.Span(Night, T(23), T(2)));
    }

    [Fact]
    public void Percent_IsShareOfAllHourColumns()
    {
        var (left, width) = TaskTimeline.Percent(Day, TaskTimeline.Span(Day, T(9), T(11)));
        Assert.Equal(10, left, 3);    // 10 格 = 600 分鐘；9:00 在第 60 分鐘
        Assert.Equal(20, width, 3);
    }

    [Fact]
    public void Lanes_OverlappingGoBelow_FreeLaneReused()
    {
        var items = new List<(int, TimeSpanOnShift)>
        {
            (1, new(480, 600)),   // 08–10
            (2, new(540, 660)),   // 09–11 和 1 重疊 → 第二條
            (3, new(600, 720)),   // 10–12 第一條空出來了
        };
        var (lane, count) = TaskTimeline.Lanes(items);
        Assert.Equal(2, count);
        Assert.Equal(0, lane[1]);
        Assert.Equal(1, lane[2]);
        Assert.Equal(0, lane[3]);
    }

    [Fact]
    public void Overlapping_FindsOnlyClashes_TouchingIsFine()
    {
        var items = new List<(int, TimeSpanOnShift)>
        {
            (1, new(480, 600)),
            (2, new(600, 720)),   // 接在 1 後面，不算重疊
            (3, new(700, 800)),   // 和 2 重疊
        };
        Assert.Equal([2, 3], TaskTimeline.Overlapping(items).Order());
    }

    [Theory]
    [InlineData(new string[0], "沖壓", true)]          // 項目不限類型
    [InlineData(new[] { "沖壓" }, null, true)]          // 機台沒填類型
    [InlineData(new[] { "沖壓", "焊接" }, "焊接", true)]
    [InlineData(new[] { "沖壓" }, "焊接", false)]
    public void Fits_ItemTypesAgainstEquipment(string[] itemTypes, string? equipType, bool expected)
    {
        Assert.Equal(expected, TaskTimeline.Fits(itemTypes, equipType));
    }

    [Fact]
    public void Within_ChecksShiftBounds()
    {
        Assert.True(TaskTimeline.Within(Day, null, null));
        Assert.True(TaskTimeline.Within(Night, T(23), T(2)));
        Assert.False(TaskTimeline.Within(Day, T(17), T(18)));
    }

    [Fact]
    public void Window_ExtendsForOvertimeAfterShift()
    {
        var ot = TaskTimeline.Span(Day, T(17, 30), T(20));
        var w = TaskTimeline.Window(Day, [ot]);
        Assert.Equal(12, TaskTimeline.HourCount(w));             // 08:00～20:00
        Assert.Equal(T(19), TaskTimeline.Hours(w)[^1]);
    }

    [Fact]
    public void Window_ExtendsBeforeShift_AlignedToAttendStart()
    {
        // 到班前 06:30 開始加班：往前補兩列，列的時間仍對齊整點（06:00、07:00、08:00…）
        var ot = TaskTimeline.Span(Day, T(6, 30), T(8));
        Assert.Equal(new TimeSpanOnShift(6 * 60 + 30, 8 * 60), ot);
        var w = TaskTimeline.Window(Day, [ot]);
        Assert.Equal(T(6), TaskTimeline.Hours(w)[0]);
        Assert.Equal(12, TaskTimeline.HourCount(w));
    }

    [Fact]
    public void Window_NightShiftOvertimeAfterMidnight()
    {
        var ot = TaskTimeline.Span(Night, T(5), T(7));
        Assert.Equal(new TimeSpanOnShift(29 * 60, 31 * 60), ot);
        var w = TaskTimeline.Window(Night, [ot]);
        Assert.Equal(T(6), TaskTimeline.Hours(w)[^1]);
    }

    [Fact]
    public void Window_IncludesTaskAfterShift_FullHeight()
    {
        // 日班 08:00–17:30，工作排到 22:00–23:00：範圍延長到 23:00，色塊高度不被切掉
        var task = TaskTimeline.Span(Day, T(22), T(23));
        Assert.Equal(new TimeSpanOnShift(22 * 60, 23 * 60), task);
        var w = TaskTimeline.Window(Day, [task]);
        Assert.Equal(new TimeSpanOnShift(8 * 60, 23 * 60), w);
        var (top, height) = TaskTimeline.Percent(w, task);
        Assert.Equal(14.0 / 15 * 100, top, 6);
        Assert.Equal(1.0 / 15 * 100, height, 6);
    }

    [Fact]
    public void Window_IncludesTaskBeforeShift_FullHeight()
    {
        // 日班 08:00–17:30，工作排在 05:10–06:00：往前補到整點（05:00），高度完整
        var task = TaskTimeline.Span(Day, T(5, 10), T(6));
        var w = TaskTimeline.Window(Day, [task]);
        Assert.Equal(5 * 60, w.Start);
        Assert.Equal(T(5), TaskTimeline.Hours(w)[0]);
        var total = TaskTimeline.HourCount(w) * 60.0;
        var (top, height) = TaskTimeline.Percent(w, task);
        Assert.Equal(10 / total * 100, top, 6);
        Assert.Equal(50 / total * 100, height, 6);
    }

    [Fact]
    public void Window_TaskAtLateNight_ShowsAtItsRealTime()
    {
        // 23:30–00:30 離日班最近的是下班後（1410–1470）：範圍延長到 00:30，高度完整
        var task = TaskTimeline.Span(Day, T(23, 30), T(0, 30));
        var w = TaskTimeline.Window(Day, [task]);
        Assert.Equal(1470, w.End);
        var (_, height) = TaskTimeline.Percent(w, task);
        Assert.Equal(60.0 / (TaskTimeline.HourCount(w) * 60) * 100, height, 6);
    }

    [Fact]
    public void Uncovered_GivesOvertimeToReport_RoundedTo15()
    {
        var shift = TaskTimeline.Span(Day, null, null);   // 08:00–17:30
        // 17:00–18:10 → 要報 17:30–18:15
        Assert.Equal([new TimeSpanOnShift(17 * 60 + 30, 18 * 60 + 15)],
            TaskTimeline.Uncovered(TaskTimeline.Span(Day, T(17), T(18, 10)), [shift]));
        // 已經有 17:30–18:00 的加班，工作到 19:00 → 只要再報 18:00–19:00
        Assert.Equal([new TimeSpanOnShift(18 * 60, 19 * 60)],
            TaskTimeline.Uncovered(TaskTimeline.Span(Day, T(17), T(19)), [shift, TaskTimeline.Span(Day, T(17, 30), T(18))]));
        // 到班前 07:20 開始 → 07:15–08:00
        Assert.Equal([new TimeSpanOnShift(7 * 60 + 15, 8 * 60)],
            TaskTimeline.Uncovered(TaskTimeline.Span(Day, T(7, 20), T(9)), [shift]));
        Assert.Empty(TaskTimeline.Uncovered(TaskTimeline.Span(Day, T(9), T(10)), [shift]));
    }

    [Fact]
    public void Covered_CountsOvertimeJoinedToShift()
    {
        List<TimeSpanOnShift> allowed = [TaskTimeline.Span(Day, null, null), TaskTimeline.Span(Day, T(17, 30), T(20))];
        Assert.True(TaskTimeline.Covered(TaskTimeline.Span(Day, T(17), T(19)), allowed));
        Assert.False(TaskTimeline.Covered(TaskTimeline.Span(Day, T(19), T(21)), allowed));
        Assert.False(TaskTimeline.Covered(TaskTimeline.Span(Day, T(17), T(19)), [TaskTimeline.Span(Day, null, null)]));
    }
}
