using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>班別用虛構的 DAY（08:00–17:00，12–13 休息）與 NIGHT（20:00–05:00，00–01 休息）。</summary>
public class LeaveCalculatorTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);

    private static readonly ShiftType Day = new()
    {
        Code = "DAY", AttendStart = T(8), AttendEnd = T(17), Break1Start = T(12), Break1End = T(13)
    };
    private static readonly ShiftType Night = new()
    {
        Code = "NIGHT", AttendStart = T(20), AttendEnd = T(5), Break1Start = T(0), Break1End = T(1)
    };
    private static readonly Dictionary<string, LeaveType> Types = new()
    {
        ["A"] = new LeaveType { Code = "A", Name = "特休", Color = "#F4B084" }
    };

    [Theory]
    [InlineData(8, 12, 4.0)]     // 上半天
    [InlineData(13, 17, 4.0)]    // 下半天
    [InlineData(8, 17, 8.0)]     // 整個班扣掉休息
    [InlineData(11, 14, 2.0)]    // 跨過休息
    public void Hours_SubtractsBreaks(int s, int e, double expected)
    {
        Assert.Equal((decimal)expected, LeaveCalculator.Hours(Day, T(s), T(e)));
    }

    [Fact]
    public void Hours_NightShiftAcrossMidnight()
    {
        Assert.Equal(8m, LeaveCalculator.Hours(Night, T(20), T(5)));
        Assert.Equal(3m, LeaveCalculator.Hours(Night, T(23), T(3)));   // 扣掉 00–01
        Assert.Equal(4m, LeaveCalculator.Hours(Night, T(1), T(5)));
    }

    [Fact]
    public void Within_ChecksShiftSpan()
    {
        Assert.True(LeaveCalculator.Within(Day, T(8), T(17)));
        Assert.False(LeaveCalculator.Within(Day, T(7), T(12)));
        Assert.False(LeaveCalculator.Within(Day, T(15), T(18)));
        Assert.True(LeaveCalculator.Within(Night, T(22), T(2)));
        Assert.False(LeaveCalculator.Within(Night, T(4), T(6)));
    }

    [Fact]
    public void IsFullDay_WhenLeavesCoverWorkHours()
    {
        var half = new Leave { StartTime = T(8), EndTime = T(12) };
        var other = new Leave { StartTime = T(13), EndTime = T(17) };
        Assert.False(LeaveCalculator.IsFullDay(Day, [half]));
        Assert.True(LeaveCalculator.IsFullDay(Day, [half, other]));
    }

    [Fact]
    public void Background_PaintsLeavePortion()
    {
        var bands = LeaveCalculator.Bands(Night, [new Leave { LeaveCode = "A", StartTime = T(1), EndTime = T(5) }], Types);
        var band = Assert.Single(bands);
        Assert.Equal(5 * 60 / 9.0 * 100 / 60, band.From, 3);   // 20:00 起 5 小時 / 9 小時
        Assert.Equal(100, band.To, 3);
        Assert.Equal("linear-gradient(to right, #FFF 0% 55.56%, #F4B084 55.56% 100%)",
            LeaveCalculator.Background("#FFF", bands));
        Assert.Equal("#FFF", LeaveCalculator.Background("#FFF", []));
    }

    [Fact]
    public void Split_RangeAcrossDaysFollowsEachShift()
    {
        var d = (int day) => new DateOnly(2026, 1, day);
        // 1/5 13:00 ～ 1/7 12:00，三天都上日班：1/5 下午、1/6 整天、1/7 上午
        var pieces = LeaveCalculator.Split(new DateTime(2026, 1, 5, 13, 0, 0), new DateTime(2026, 1, 7, 12, 0, 0),
            [(d(5), Day), (d(6), Day), (d(7), Day)]);
        Assert.Equal([(d(5), T(13), T(17)), (d(6), T(8), T(17)), (d(7), T(8), T(12))], pieces);

        // 休息日不在 workDays 裡，就不產生
        Assert.Equal(2, LeaveCalculator.Split(new DateTime(2026, 1, 5, 8, 0, 0), new DateTime(2026, 1, 7, 17, 0, 0),
            [(d(5), Day), (d(7), Day)]).Count);
    }

    [Fact]
    public void Split_NightShiftBelongsToStartDay()
    {
        var d = (int day) => new DateOnly(2026, 1, day);
        // 1/6 01:00 ～ 05:00 是 1/5 夜班的後半段
        var pieces = LeaveCalculator.Split(new DateTime(2026, 1, 6, 1, 0, 0), new DateTime(2026, 1, 6, 5, 0, 0),
            [(d(5), Night), (d(6), Night)]);
        Assert.Equal([(d(5), T(1), T(5))], pieces);
    }

    [Fact]
    public void DayHours_SubtractsLeave()
    {
        var shifts = new Dictionary<string, ShiftType> { ["DAY"] = Day };
        var a = new Attendance { ShiftCode = "DAY", AttendanceCode = Codes.Attendance.Work };
        var (hours, _) = OvertimeCalculator.DayHours(a, shifts, [], [new Leave { StartTime = T(8), EndTime = T(12) }]);
        Assert.Equal(4m, hours);
    }
}
