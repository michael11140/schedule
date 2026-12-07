using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>班別用虛構代碼 DAY（有固定加班 1 小時、上限 46）與 NIGHT（無固定加班、上限 40）。</summary>
public class OvertimeCalculatorTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);
    private static DateOnly D(int day) => new(2026, 1, day);

    private static readonly Dictionary<string, ShiftType> Shifts = new()
    {
        ["DAY"] = new ShiftType { Code = "DAY", FixedOtStart = T(17), FixedOtEnd = T(18), MonthlyOtCap = 46 },
        ["NIGHT"] = new ShiftType { Code = "NIGHT", MonthlyOtCap = 40 }
    };

    [Theory]
    [InlineData(18, 0, 20, 0, 2.0)]
    [InlineData(22, 0, 2, 0, 4.0)]     // 跨夜
    [InlineData(8, 30, 10, 0, 1.5)]
    public void Hours_HandlesOvernight(int sh, int sm, int eh, int em, double expected)
    {
        Assert.Equal((decimal)expected, OvertimeCalculator.Hours(T(sh, sm), T(eh, em)));
    }

    private static Overtime Ot(string emp, int day, TimeOnly s, TimeOnly e, int breakMinutes = 0) =>
        new() { EmpNo = emp, WorkDate = D(day), StartTime = s, EndTime = e, BreakMinutes = breakMinutes };

    [Theory]
    [InlineData(8, 0, 17, 0, 60, 8.0)]     // 休息日整班：9 小時扣休息 1 小時
    [InlineData(20, 0, 5, 0, 45, 8.25)]    // 跨夜扣休息
    [InlineData(18, 0, 20, 0, 0, 2.0)]     // 舊資料、自動報的加班：休息 0
    [InlineData(18, 0, 19, 0, 90, 0.0)]    // 休息比區間長：最少 0
    public void HoursOfOvertime_SubtractsBreak(int sh, int sm, int eh, int em, int breakMinutes, double expected)
    {
        Assert.Equal((decimal)expected, OvertimeCalculator.Hours(Ot("E1", 3, T(sh, sm), T(eh, em), breakMinutes)));
    }

    [Fact]
    public void MonthTotals_RegisteredSubtractsBreak()
    {
        var attendances = new[]
        {
            new Attendance { EmpNo = "E1", WorkDate = D(3), ShiftCode = null, AttendanceCode = Codes.Attendance.Overtime }
        };
        var overtimes = new[] { Ot("E1", 3, T(8), T(17), 60), Ot("E1", 3, T(18), T(19, 30)) };
        var t = OvertimeCalculator.MonthTotals(attendances, overtimes, Shifts)["E1"];
        Assert.Equal(9.5m, t.Registered);
    }

    [Fact]
    public void DayHours_RestDayOvertimeSubtractsBreak()
    {
        var a = new Attendance { EmpNo = "E1", WorkDate = D(3), ShiftCode = null, AttendanceCode = Codes.Attendance.Overtime };
        var (hours, cap) = OvertimeCalculator.DayHours(a, Shifts, [Ot("E1", 3, T(8), T(20), 60)]);
        Assert.Equal(11m, hours);
        Assert.Equal(OvertimeCalculator.DefaultDailyCap, cap);
    }

    [Fact]
    public void Overlaps_TouchingIsNotOverlap()
    {
        Assert.False(OvertimeCalculator.Overlaps(T(18), T(20), T(20), T(22)));
        Assert.True(OvertimeCalculator.Overlaps(T(18), T(21), T(20), T(22)));
        Assert.True(OvertimeCalculator.Overlaps(T(22), T(2), T(23), T(1)));
    }

    [Fact]
    public void DayHours_ShiftMinusBreaksPlusOvertime()
    {
        var shifts = new Dictionary<string, ShiftType>
        {
            ["DAY"] = new ShiftType
            {
                Code = "DAY", AttendStart = T(8), AttendEnd = T(17),
                Break1Start = T(12), Break1End = T(13), DailyHourCap = 12
            }
        };
        var work = new Attendance { EmpNo = "E1", WorkDate = D(1), ShiftCode = "DAY", AttendanceCode = "WORK" };
        var ots = new[] { new Overtime { StartTime = T(17), EndTime = T(21) } };

        Assert.Equal(8m, OvertimeCalculator.ShiftWorkHours(shifts["DAY"]));
        Assert.Equal((12m, 12m), OvertimeCalculator.DayHours(work, shifts, ots));

        var rest = new Attendance { EmpNo = "E1", WorkDate = D(2), AttendanceCode = "OT" };
        Assert.Equal((4m, OvertimeCalculator.DefaultDailyCap), OvertimeCalculator.DayHours(rest, shifts, ots));
    }

    [Fact]
    public void MonthTotals_AddsFixedOnWorkDaysAndUsesLastShiftCap()
    {
        var attendances = new[]
        {
            new Attendance { EmpNo = "E1", WorkDate = D(1), ShiftCode = "DAY", AttendanceCode = "WORK" },
            new Attendance { EmpNo = "E1", WorkDate = D(2), ShiftCode = "DAY", AttendanceCode = "WORK" },
            new Attendance { EmpNo = "E1", WorkDate = D(3), ShiftCode = null, AttendanceCode = "OFF" },
            new Attendance { EmpNo = "E2", WorkDate = D(1), ShiftCode = "DAY", AttendanceCode = "WORK" },
            new Attendance { EmpNo = "E2", WorkDate = D(2), ShiftCode = "NIGHT", AttendanceCode = "WORK" }
        };
        var overtimes = new[]
        {
            new Overtime { EmpNo = "E1", WorkDate = D(1), StartTime = T(18), EndTime = T(20) },
            new Overtime { EmpNo = "E1", WorkDate = D(3), StartTime = T(8), EndTime = T(17) }
        };

        var totals = OvertimeCalculator.MonthTotals(attendances, overtimes, Shifts);

        Assert.Equal(2m, totals["E1"].Fixed);
        Assert.Equal(11m, totals["E1"].Registered);
        Assert.Equal(13m, totals["E1"].Total);
        Assert.Equal(46m, totals["E1"].Cap);
        Assert.Equal(1m, totals["E2"].Fixed);
        Assert.Equal(40m, totals["E2"].Cap);   // 月底換成夜班，用夜班的上限
        Assert.False(totals["E2"].IsOver);
    }

    [Fact]
    public void MonthTotals_HolidayWorkCountsWholeShift()
    {
        // 虛構班別 HD：08:00–17:00、12:00–13:00 休息 → 一個班 8 小時；固定加班 1 小時
        var shifts = new Dictionary<string, ShiftType>
        {
            ["HD"] = new ShiftType
            {
                Code = "HD", AttendStart = T(8), AttendEnd = T(17), Break1Start = T(12), Break1End = T(13),
                FixedOtStart = T(17), FixedOtEnd = T(18), MonthlyOtCap = 10
            }
        };
        var attendances = new[]
        {
            new Attendance { EmpNo = "E1", WorkDate = D(1), ShiftCode = "HD", AttendanceCode = "WORK" }, // 國定假日上班
            new Attendance { EmpNo = "E1", WorkDate = D(2), ShiftCode = "HD", AttendanceCode = "WORK" },
            new Attendance { EmpNo = "E2", WorkDate = D(1), ShiftCode = null, AttendanceCode = "HOLIDAY" } // 國定假日放假
        };
        var holidays = new HashSet<DateOnly> { D(1) };

        var totals = OvertimeCalculator.MonthTotals(attendances, [], shifts, holidays);

        Assert.Equal(8m, totals["E1"].Holiday);
        Assert.Equal(2m, totals["E1"].Fixed);
        Assert.Equal(10m, totals["E1"].Total);
        Assert.False(totals["E1"].IsOver);       // 剛好 10，不算超過
        Assert.Equal(0m, totals["E2"].Total);
    }
}
