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

    // 虛構班別 HD：08:00–18:30、12:00–13:00 休息 → 上班 9.5 小時（含 17:30–18:30 固定加班 1 小時）
    private static Dictionary<string, ShiftType> HolidayShifts() => new()
    {
        ["HD"] = new ShiftType
        {
            Code = "HD", AttendStart = T(8), AttendEnd = T(18, 30), Break1Start = T(12), Break1End = T(13),
            FixedOtStart = T(17, 30), FixedOtEnd = T(18, 30), MonthlyOtCap = 46
        }
    };
    private static readonly IReadOnlySet<DateOnly> Holiday1 = new HashSet<DateOnly> { D(1) };

    [Fact]
    public void MonthTotals_國定假日上班_只算超過8小時且固定加班不重複()
    {
        var attendances = new[]
        {
            new Attendance { EmpNo = "E1", WorkDate = D(1), ShiftCode = "HD", AttendanceCode = "WORK" }, // 國定假日上班
            new Attendance { EmpNo = "E1", WorkDate = D(2), ShiftCode = "HD", AttendanceCode = "WORK" },
            new Attendance { EmpNo = "E2", WorkDate = D(1), ShiftCode = null, AttendanceCode = "HOLIDAY" } // 國定假日放假
        };

        var totals = OvertimeCalculator.MonthTotals(attendances, [], HolidayShifts(), Holiday1);

        Assert.Equal(1.5m, totals["E1"].Holiday);
        Assert.Equal(1m, totals["E1"].Fixed);        // 只有 1/2 號平日的固定加班，國定假日那天不再加
        Assert.Equal(2.5m, totals["E1"].Total);
        Assert.Equal(0m, totals["E2"].Total);
    }

    [Fact]
    public void MonthTotals_國定假日上班又登記加班_登記欄不含這筆()
    {
        var attendances = new[] { new Attendance { EmpNo = "E1", WorkDate = D(1), ShiftCode = "HD", AttendanceCode = "WORK" } };
        var t = OvertimeCalculator.MonthTotals(attendances, [Ot("E1", 1, T(18, 30), T(20, 30))], HolidayShifts(), Holiday1)["E1"];

        Assert.Equal(3.5m, t.Holiday);
        Assert.Equal(0m, t.Registered);
        Assert.Equal(0m, t.Fixed);
        Assert.Equal(3.5m, t.Total);
    }

    [Theory]
    [InlineData(6, 0)]
    [InlineData(8, 0)]
    [InlineData(10, 2)]
    public void MonthTotals_國定假日原本休息來加班_超過8小時才算(int hours, double expected)
    {
        var attendances = new[] { new Attendance { EmpNo = "E1", WorkDate = D(1), ShiftCode = null, AttendanceCode = Codes.Attendance.Overtime } };
        var t = OvertimeCalculator.MonthTotals(attendances, [Ot("E1", 1, T(8), T(8 + hours))], HolidayShifts(), Holiday1)["E1"];

        Assert.Equal((decimal)expected, t.Holiday);
        Assert.Equal(0m, t.Registered);
        Assert.Equal((decimal)expected, t.Total);
    }

    [Fact]
    public void MonthTotals_國定假日有加班但沒出勤資料_也套規則()
    {
        var t = OvertimeCalculator.MonthTotals([], [Ot("E9", 1, T(8), T(18))], HolidayShifts(), Holiday1)["E9"];
        Assert.Equal(2m, t.Holiday);
        Assert.Equal(0m, t.Registered);
    }

    [Fact]
    public void MonthTotals_非國定假日照舊_固定加班和登記都算()
    {
        var attendances = new[]
        {
            new Attendance { EmpNo = "E1", WorkDate = D(2), ShiftCode = "HD", AttendanceCode = "WORK" }
        };
        var t = OvertimeCalculator.MonthTotals(attendances, [Ot("E1", 2, T(18, 30), T(20, 30))], HolidayShifts(), Holiday1)["E1"];

        Assert.Equal(1m, t.Fixed);
        Assert.Equal(2m, t.Registered);
        Assert.Equal(0m, t.Holiday);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(7.5, 0)]
    [InlineData(8, 0)]      // 剛好 8 小時
    [InlineData(8.25, 0.25)]
    [InlineData(9.5, 1.5)]
    public void HolidayCounted_邊界(double dayHours, double expected)
    {
        Assert.Equal((decimal)expected, OvertimeCalculator.HolidayCounted((decimal)dayHours));
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(6, 2)]
    [InlineData(9.5, 0)]
    public void HolidayFree_當天還剩的免計入額度(double dayHours, double expected)
    {
        Assert.Equal((decimal)expected, OvertimeCalculator.HolidayFree((decimal)dayHours));
    }

    // ---- 月加班等級（46 / 60 / 80）----

    [Theory]
    [InlineData(0, OtLevel.Within)]
    [InlineData(46, OtLevel.Within)]          // 剛好等於上限不算超過
    [InlineData(46.5, OtLevel.OverCap)]
    [InlineData(60, OtLevel.OverCap)]         // 剛好等於異常不算超過異常
    [InlineData(60.5, OtLevel.OverAbnormal)]
    [InlineData(80, OtLevel.OverAbnormal)]    // 剛好等於最終不算超過最終
    [InlineData(80.5, OtLevel.OverFinal)]
    public void Level_邊界(double total, OtLevel expected)
    {
        Assert.Equal(expected, OvertimeCalculator.Level((decimal)total, 46, 60, 80));
    }

    [Fact]
    public void Level_三個上限相同時一超過就是最終()
    {
        Assert.Equal(OtLevel.Within, OvertimeCalculator.Level(50, 50, 50, 50));
        Assert.Equal(OtLevel.OverFinal, OvertimeCalculator.Level(50.5m, 50, 50, 50));
    }

    [Fact]
    public void MonthTotals_帶三個上限和等級_月底換班用最後一個班別()
    {
        var shifts = new Dictionary<string, ShiftType>
        {
            ["DAY"] = new() { Code = "DAY", MonthlyOtCap = 46, AbnormalOtCap = 60, FinalOtCap = 80 },
            ["NIGHT"] = new() { Code = "NIGHT", MonthlyOtCap = 40, AbnormalOtCap = 50, FinalOtCap = 70 },
        };
        var attendances = new[]
        {
            new Attendance { EmpNo = "E1", WorkDate = D(1), ShiftCode = "DAY", AttendanceCode = Codes.Attendance.Work },
            new Attendance { EmpNo = "E1", WorkDate = D(2), ShiftCode = "NIGHT", AttendanceCode = Codes.Attendance.Work },
        };
        var overtimes = new[] { new Overtime { EmpNo = "E1", WorkDate = D(1), StartTime = T(18), EndTime = T(18) .AddHours(5) } };
        var t = OvertimeCalculator.MonthTotals(attendances, overtimes, shifts)["E1"];
        Assert.Equal((40m, 50m, 70m), (t.Cap, t.AbnormalCap, t.FinalCap));
        Assert.Equal(OtLevel.Within, t.Level);
        Assert.Equal(OtLevel.OverAbnormal, new MonthOvertime("E1", 0, 55, 40, 0, 50, 70).Level);
    }

    [Fact]
    public void MonthTotals_沒有班別時用預設上限()
    {
        var t = OvertimeCalculator.MonthTotals([], [new Overtime { EmpNo = "E9", WorkDate = D(1), StartTime = T(8), EndTime = T(10) }], Shifts)["E9"];
        Assert.Equal((46m, 60m, 80m), (t.Cap, t.AbnormalCap, t.FinalCap));
    }

    [Fact]
    public void OtLevelUi_上限內沒有class()
    {
        Assert.Equal("", OtLevelUi.Css(OtLevel.Within));
        Assert.Equal("ot-lv3", OtLevelUi.Css(OtLevel.OverFinal));
    }
}
