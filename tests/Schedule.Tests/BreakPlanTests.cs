using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>班別用虛構的 DAY（08:00–17:30，休息 12:00–12:30、15:00–15:15）。</summary>
public class BreakPlanTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);

    private static ShiftType Shift(TimeOnly? b1s = null, TimeOnly? b1e = null, TimeOnly? b2s = null, TimeOnly? b2e = null,
        TimeOnly? start = null, TimeOnly? end = null) => new()
    {
        Code = "DAY", AttendStart = start ?? T(8), AttendEnd = end ?? T(17, 30),
        Break1Start = b1s, Break1End = b1e, Break2Start = b2s, Break2End = b2e
    };

    private static readonly ShiftType Day = Shift(T(12), T(12, 30), T(15), T(15, 15));

    [Fact]
    public void FromShift_ListsBothBreaks()
    {
        var plan = BreakPlan.FromShift(Day);
        Assert.Equal([new BreakSlot(T(12), T(12, 30)), new BreakSlot(T(15), T(15, 15))], plan);
    }

    [Fact]
    public void FromShift_NoBreaks_OrNullShift_IsEmpty()
    {
        Assert.Empty(BreakPlan.FromShift(Shift()));
        Assert.Empty(BreakPlan.FromShift(null));
    }

    [Fact]
    public void FromShift_OnlyBreak1_IsOneSlot()
        => Assert.Single(BreakPlan.FromShift(Shift(T(12), T(13))));

    [Fact]
    public void FromShift_SkipsOverlappingOrTooLong()
    {
        // 休息 2 蓋到休息 1、超過 4 小時的都放不進資料庫，略過
        Assert.Single(BreakPlan.FromShift(Shift(T(12), T(13), T(12, 30), T(13, 30))));
        Assert.Empty(BreakPlan.FromShift(Shift(T(10), T(15))));
    }

    [Fact]
    public void FromShift_NightShiftBreakAcrossMidnight_IsKept()
        => Assert.Equal([new BreakSlot(T(23, 30), T(0, 30))], BreakPlan.FromShift(Shift(T(23, 30), T(0, 30), start: T(20), end: T(8))));

    [Fact]
    public void IsAdjusted_SameAsPlan_IsFalse_EvenIfOrderDiffers()
    {
        Assert.False(BreakPlan.IsAdjusted(Day, new[] { new BreakSlot(T(12), T(12, 30)), new BreakSlot(T(15), T(15, 15)) }));
        Assert.False(BreakPlan.IsAdjusted(Day, new[] { new BreakSlot(T(15), T(15, 15)), new BreakSlot(T(12), T(12, 30)) }));
    }

    [Fact]
    public void IsAdjusted_MovedAddedOrRemoved_IsTrue()
    {
        Assert.True(BreakPlan.IsAdjusted(Day, new[] { new BreakSlot(T(12, 15), T(12, 45)), new BreakSlot(T(15), T(15, 15)) }));
        Assert.True(BreakPlan.IsAdjusted(Day, new[] { new BreakSlot(T(12), T(12, 30)) }));
        Assert.True(BreakPlan.IsAdjusted(Day, new[] { new BreakSlot(T(12), T(12, 30)), new BreakSlot(T(15), T(15, 15)), new BreakSlot(T(10), T(10, 15)) }));
    }

    [Fact]
    public void IsAdjusted_AllDeleted_IsTrue_ButNoPlanAndNoRowsIsFalse()
    {
        Assert.True(BreakPlan.IsAdjusted(Day, Array.Empty<BreakSlot>()));
        Assert.False(BreakPlan.IsAdjusted(Shift(), Array.Empty<BreakSlot>()));
        Assert.False(BreakPlan.IsAdjusted((ShiftType?)null, Array.Empty<BreakSlot>()));
    }

    [Fact]
    public void IsAdjusted_AcceptsDailyBreakRows()
    {
        var rows = new List<DailyBreak>
        {
            new() { StartTime = T(15), EndTime = T(15, 15) },
            new() { StartTime = T(12), EndTime = T(12, 30) },
        };
        Assert.False(BreakPlan.IsAdjusted(Day, rows));
        rows.RemoveAt(0);
        Assert.True(BreakPlan.IsAdjusted(Day, rows));
    }

    // ---------- Validate ----------

    private static readonly TimeSpanOnShift DayWindow = TaskTimeline.Window(Day);   // 08:00–17:30

    [Fact]
    public void Validate_AcceptsQuarterHourInsideWindow_EvenWhenOverlappingWork()
        => Assert.Null(BreakPlan.Validate(new PassThroughLocalizer(), Day, DayWindow, T(10, 15), T(10, 45)));

    [Fact]
    public void Validate_RejectsNonQuarterHour()
        => Assert.NotNull(BreakPlan.Validate(new PassThroughLocalizer(), Day, DayWindow, T(10, 5), T(10, 45)));

    [Fact]
    public void Validate_RejectsSameStartEnd()
        => Assert.NotNull(BreakPlan.Validate(new PassThroughLocalizer(), Day, DayWindow, T(10), T(10)));

    [Fact]
    public void Validate_RejectsLongerThanFourHours_ButFourHoursIsFine()
    {
        Assert.Null(BreakPlan.Validate(new PassThroughLocalizer(), Day, DayWindow, T(9), T(13)));
        Assert.NotNull(BreakPlan.Validate(new PassThroughLocalizer(), Day, DayWindow, T(9), T(13, 15)));
    }

    [Fact]
    public void Validate_RejectsOutsideWindow()
    {
        Assert.NotNull(BreakPlan.Validate(new PassThroughLocalizer(), Day, DayWindow, T(7, 30), T(8, 30)));
        Assert.NotNull(BreakPlan.Validate(new PassThroughLocalizer(), Day, DayWindow, T(17), T(18)));
        Assert.Null(BreakPlan.Validate(new PassThroughLocalizer(), Day, DayWindow, T(17), T(17, 30)));
    }

    [Fact]
    public void Validate_NightShiftAcrossMidnight_IsInside()
    {
        var night = Shift(start: T(20), end: T(8));
        var w = TaskTimeline.Window(night);
        Assert.Null(BreakPlan.Validate(new PassThroughLocalizer(), night, w, T(23, 30), T(0, 30)));
        Assert.Null(BreakPlan.Validate(new PassThroughLocalizer(), night, w, T(1), T(1, 30)));
        Assert.NotNull(BreakPlan.Validate(new PassThroughLocalizer(), night, w, T(8), T(9)));
    }

    [Fact]
    public void Validate_OvertimeExtendsTheWindow()
    {
        var w = TaskTimeline.Window(Day, [new TimeSpanOnShift(17 * 60 + 30, 19 * 60)]);
        Assert.Null(BreakPlan.Validate(new PassThroughLocalizer(), Day, w, T(18), T(18, 30)));
    }
}
