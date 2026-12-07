using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>加班的休息：預設休息（DefaultBreak）、驗證（CheckBreak）、上限計算扣休息。</summary>
public class OvertimeBreakTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);

    /// <summary>日班 08:00–17:00，休息 1 為 12:00–13:00，休息 2 為 15:00–15:15。</summary>
    private static readonly ShiftType Day = new()
    {
        Code = "DAY", AttendStart = T(8), AttendEnd = T(17),
        Break1Start = T(12), Break1End = T(13), Break2Start = T(15), Break2End = T(15, 15), MonthlyOtCap = 46
    };

    /// <summary>夜班 20:00–08:00，休息 1 為 00:00–01:00。</summary>
    private static readonly ShiftType Night = new()
    {
        Code = "NIGHT", AttendStart = T(20), AttendEnd = T(8), Break1Start = T(0), Break1End = T(1), MonthlyOtCap = 40
    };

    [Fact]
    public void DefaultBreak_沒重疊為0() =>
        Assert.Equal(0, OvertimeCalculator.DefaultBreak(Day, T(18), T(20)));

    [Fact]
    public void DefaultBreak_完全包含兩段休息() =>
        Assert.Equal(75, OvertimeCalculator.DefaultBreak(Day, T(8), T(17)));

    [Fact]
    public void DefaultBreak_部分重疊() =>
        Assert.Equal(30, OvertimeCalculator.DefaultBreak(Day, T(12, 30), T(14)));

    [Fact]
    public void DefaultBreak_跨夜班的休息落在隔天凌晨() =>
        Assert.Equal(60, OvertimeCalculator.DefaultBreak(Night, T(22), T(4)));

    [Fact]
    public void DefaultBreak_加班自己跨夜_休息在午夜後() =>
        Assert.Equal(30, OvertimeCalculator.DefaultBreak(Night, T(23), T(0, 30)));

    [Fact]
    public void DefaultBreak_加班區間不含午夜時跨夜班休息不算() =>
        Assert.Equal(0, OvertimeCalculator.DefaultBreak(Night, T(2), T(6)));

    [Fact]
    public void DefaultBreak_班別沒有休息或沒有班別為0()
    {
        var noBreak = new ShiftType { Code = "X", AttendStart = T(8), AttendEnd = T(17) };
        Assert.Equal(0, OvertimeCalculator.DefaultBreak(noBreak, T(8), T(17)));
        Assert.Equal(0, OvertimeCalculator.DefaultBreak(null, T(8), T(17)));
    }

    [Theory]
    [InlineData(18, 20, 0, OvertimeCalculator.BreakCheck.Ok)]
    [InlineData(18, 20, 105, OvertimeCalculator.BreakCheck.Ok)]
    [InlineData(18, 20, 120, OvertimeCalculator.BreakCheck.TooLong)]     // 休息 ≥ 區間
    [InlineData(18, 20, 135, OvertimeCalculator.BreakCheck.TooLong)]
    [InlineData(18, 20, 10, OvertimeCalculator.BreakCheck.NotQuarter)]   // 非 15 的倍數
    [InlineData(18, 20, -15, OvertimeCalculator.BreakCheck.NotQuarter)]
    [InlineData(22, 2, 225, OvertimeCalculator.BreakCheck.Ok)]           // 跨夜 4 小時
    [InlineData(22, 2, 240, OvertimeCalculator.BreakCheck.TooLong)]
    public void CheckBreak_驗證(int sh, int eh, int breakMinutes, OvertimeCalculator.BreakCheck expected) =>
        Assert.Equal(expected, OvertimeCalculator.CheckBreak(T(sh), T(eh), breakMinutes));

    [Fact]
    public void 每月加班上限和每日工時上限都扣休息()
    {
        var shifts = new Dictionary<string, ShiftType> { ["DAY"] = Day };
        var att = new Attendance { EmpNo = "E1", WorkDate = new DateOnly(2026, 1, 3), ShiftCode = null, AttendanceCode = Codes.Attendance.Off };
        var ot = new Overtime { EmpNo = "E1", WorkDate = att.WorkDate, StartTime = T(8), EndTime = T(17), BreakMinutes = 75 };

        // 每日：休息日只算加班，9 小時扣 75 分鐘
        var (hours, _) = OvertimeCalculator.DayHours(att, shifts, [ot]);
        Assert.Equal(7.75m, hours);

        // 每月：登記的加班合計用同一個算法
        var totals = OvertimeCalculator.MonthTotals([att], [ot], shifts);
        Assert.Equal(7.75m, totals["E1"].Registered);
    }

    [Fact]
    public void ShiftGuess_當天優先_再找前面最近_再找後面最近()
    {
        DateOnly D(int d) => new(2026, 1, d);
        (DateOnly, string?)[] days = [(D(1), "A"), (D(2), "B"), (D(3), null), (D(4), null), (D(6), "C")];
        Assert.Equal("B", ShiftGuess.Nearest(days, D(2)));
        Assert.Equal("B", ShiftGuess.Nearest(days, D(4)));   // 前面最近
        Assert.Equal("A", ShiftGuess.Nearest(days.Skip(0).Where(x => x.Item1 != D(2)), D(3)));
        Assert.Equal("A", ShiftGuess.Nearest([(D(1), "A"), (D(6), "C")], D(5)));   // 前面最近優先於後面
        Assert.Equal("C", ShiftGuess.Nearest([(D(6), "C")], D(5)));                // 只有後面
        Assert.Null(ShiftGuess.Nearest([(D(3), (string?)null)], D(5)));
    }
}
