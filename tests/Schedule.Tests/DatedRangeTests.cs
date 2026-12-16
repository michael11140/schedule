using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>加班、工作的開始／結束日期：時間軸位置、軸分鐘與日期的換算、時數、驗證、顯示。班別用虛構的 DAY（07:30–19:30）與 NIGHT（19:30–07:30）。</summary>
public class DatedRangeTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);
    private static DateOnly D(int month, int day) => new(2026, month, day);
    private static readonly DateOnly Work = D(12, 15);

    private static readonly ShiftType Day = new() { Code = "DAY", AttendStart = T(7, 30), AttendEnd = T(19, 30) };
    private static readonly ShiftType Night = new() { Code = "NIGHT", AttendStart = T(19, 30), AttendEnd = T(7, 30) };

    // ---------- 時間軸位置 ----------

    [Fact]
    public void Span_夜班隔天凌晨2點_算在前一天那一欄班開始之後()
    {
        // 12/15 的夜班，隔天（12/16）02:00–04:00：從 12/15 0 點算 1560–1680，落在班 1170–1890 之內
        var span = TaskTimeline.Span(Work, D(12, 16), T(2), D(12, 16), T(4));
        Assert.Equal(new TimeSpanOnShift(1560, 1680), span);
        var shift = TaskTimeline.ShiftSpan(Night);
        Assert.True(TaskTimeline.Covered(span, [shift]));
    }

    [Fact]
    public void Span_日班到班前的早班加班_在班之前()
    {
        var span = TaskTimeline.Span(Work, Work, T(5, 30), Work, T(7, 30));
        Assert.Equal(new TimeSpanOnShift(330, 450), span);
        Assert.True(span.End <= TaskTimeline.ShiftSpan(Day).Start);
        // 表的時間範圍往前延長到整小時（07:30 往前取 05:30）
        Assert.Equal(330, TaskTimeline.Window(Day, [span]).Start);
    }

    [Fact]
    public void Span_開始日期在前一天_軸分鐘是負的()
    {
        var span = TaskTimeline.Span(Work, D(12, 14), T(23), Work, T(2));
        Assert.Equal(new TimeSpanOnShift(-60, 120), span);
    }

    [Fact]
    public void Span_同樣的鐘點日期不同_位置不同_不再猜是哪一天()
    {
        // 舊算法（沒有日期）日班 02:00–04:00 會挑離班最近的那天；有日期後完全由日期決定
        var a = TaskTimeline.Span(Work, Work, T(2), Work, T(4));
        var b = TaskTimeline.Span(Work, D(12, 16), T(2), D(12, 16), T(4));
        Assert.Equal(new TimeSpanOnShift(120, 240), a);
        Assert.Equal(new TimeSpanOnShift(1560, 1680), b);
    }

    [Fact]
    public void Span_工作用開始結束日期算()
    {
        var timed = new WorkTask { WorkDate = Work, StartDate = Work, StartTime = T(22), EndDate = D(12, 16), EndTime = T(2) };
        Assert.Equal(new TimeSpanOnShift(1320, 1560), TaskTimeline.Span(timed));
    }

    [Fact]
    public void Span_一筆加班()
    {
        var ot = TestOvertime.Make("E1", Work, T(7, 30), T(9), startOffsetDays: 1);
        Assert.Equal(new TimeSpanOnShift(1440 + 450, 1440 + 540), TaskTimeline.Span(ot));
    }

    // ---------- 軸分鐘 ↔ 日期＋時間 ----------

    [Theory]
    [InlineData(0, 15, 0, 0)]
    [InlineData(1170, 15, 19, 30)]
    [InlineData(1439, 15, 23, 59)]
    [InlineData(1440, 16, 0, 0)]
    [InlineData(1560, 16, 2, 0)]
    [InlineData(-60, 14, 23, 0)]
    [InlineData(-1440, 14, 0, 0)]
    [InlineData(2880, 17, 0, 0)]
    public void FromMinute_日期等於所屬日加上分鐘除以1440的下界(int minutes, int day, int hour, int minute)
    {
        var (date, time) = TaskTimeline.FromMinute(Work, minutes);
        Assert.Equal(D(12, day), date);
        Assert.Equal(T(hour, minute), time);
        // 換回去一樣
        Assert.Equal(minutes, TaskTimeline.Minute(Work, date, time));
    }

    // ---------- 時數 ----------

    [Fact]
    public void Hours_跨午夜加班_用結束日期時間減開始日期時間()
    {
        var ot = TestOvertime.Make("E1", Work, T(22), T(2));
        Assert.Equal(D(12, 16), ot.EndDate);
        Assert.Equal(4m, OvertimeCalculator.Hours(ot));
    }

    [Fact]
    public void Hours_扣休息_跨日()
    {
        var ot = TestOvertime.Make("E1", Work, T(19, 30), T(7, 30), breakMinutes: 90);
        Assert.Equal(10.5m, OvertimeCalculator.Hours(ot));
    }

    [Fact]
    public void Hours_同一時間隔天結束是24小時()
    {
        var ot = new Overtime { WorkDate = Work, StartDate = Work, StartTime = T(8), EndDate = D(12, 16), EndTime = T(8) };
        Assert.Equal(24m, OvertimeCalculator.Hours(ot));
    }

    [Fact]
    public void Hours_開始日期在前一天_月合計仍算在所屬日()
    {
        // 所屬日 12/15、開始 12/14 22:00 到 12/15 02:00：4 小時，登記在 12/15
        var ot = TestOvertime.Make("E1", Work, T(22), T(2), startOffsetDays: -1);
        var totals = OvertimeCalculator.MonthTotals(
            [new Attendance { EmpNo = "E1", WorkDate = Work, AttendanceCode = Codes.Attendance.Off }], [ot],
            new Dictionary<string, ShiftType>());
        Assert.Equal(4m, totals["E1"].Registered);
    }

    [Fact]
    public void Minutes_跨日()
    {
        Assert.Equal(240, OvertimeCalculator.Minutes(Work, T(22), D(12, 16), T(2)));
        Assert.Equal(-60, OvertimeCalculator.Minutes(Work, T(22), Work, T(21)));
    }

    [Fact]
    public void DefaultBreak_用軸分鐘_夜班隔天凌晨的休息()
    {
        var night = new ShiftType { Code = "N", AttendStart = T(19, 30), AttendEnd = T(7, 30), Break1Start = T(0), Break1End = T(1) };
        // 12/15 22:00–12/16 04:00（軸 1320–1680）包含隔天 00:00–01:00 的休息
        Assert.Equal(60, OvertimeCalculator.DefaultBreak(night, 1320, 1680));
        // 12/16 02:00–04:00 不含休息
        Assert.Equal(0, OvertimeCalculator.DefaultBreak(night, 1560, 1680));
        // 開始在前一天：12/14 23:00–12/15 02:00（軸 -60–120）含 12/15 00:00–01:00
        Assert.Equal(60, OvertimeCalculator.DefaultBreak(night, -60, 120));
    }

    [Fact]
    public void CheckBreak_用區間長度()
    {
        Assert.Equal(OvertimeCalculator.BreakCheck.Ok, OvertimeCalculator.CheckBreak(240, 225));
        Assert.Equal(OvertimeCalculator.BreakCheck.TooLong, OvertimeCalculator.CheckBreak(240, 240));
        Assert.Equal(OvertimeCalculator.BreakCheck.NotQuarter, OvertimeCalculator.CheckBreak(240, 10));
    }

    // ---------- 驗證 ----------

    [Fact]
    public void CheckRange_夜班跨日_沒問題()
        => Assert.Empty(TimeInputRules.CheckRange(Work, Work, T(19, 30), D(12, 16), T(7, 30)));

    [Fact]
    public void CheckRange_結束不晚於開始()
    {
        Assert.Equal([TimeInputRules.RangeProblem.EndNotAfterStart], TimeInputRules.CheckRange(Work, Work, T(10), Work, T(10)));
        Assert.Equal([TimeInputRules.RangeProblem.EndNotAfterStart], TimeInputRules.CheckRange(Work, Work, T(10), Work, T(9)));
        Assert.Equal([TimeInputRules.RangeProblem.EndNotAfterStart], TimeInputRules.CheckRange(Work, D(12, 16), T(2), Work, T(23)));
    }

    [Fact]
    public void CheckRange_最長24小時()
    {
        Assert.Empty(TimeInputRules.CheckRange(Work, Work, T(8), D(12, 16), T(8)));
        Assert.Equal([TimeInputRules.RangeProblem.TooLong], TimeInputRules.CheckRange(Work, Work, T(8), D(12, 16), T(8, 5)));
    }

    [Theory]
    [InlineData(14, false)]   // 前一天
    [InlineData(15, false)]
    [InlineData(16, false)]   // 後一天
    [InlineData(13, true)]
    [InlineData(17, true)]
    public void CheckRange_開始日期要在所屬日前後一天內(int startDay, bool outOfRange)
    {
        var problems = TimeInputRules.CheckRange(Work, D(12, startDay), T(8), D(12, startDay), T(9));
        Assert.Equal(outOfRange, problems.Contains(TimeInputRules.RangeProblem.StartDateOutOfRange));
    }

    // ---------- 顯示 ----------

    [Fact]
    public void 時間文字_同一天只顯示時間_跨日帶日期()
    {
        Assert.Equal("22:00–23:00", TimeRange.Text(Work, T(22), Work, T(23)));
        Assert.Equal("12/15 22:00–12/16 02:00", TimeRange.Text(Work, T(22), D(12, 16), T(2)));
    }

    [Fact]
    public void 工作的時間文字()
    {
        var L = EnglishLocalizer.Instance;
        var night = new WorkTask { WorkDate = Work, StartDate = Work, StartTime = T(22), EndDate = D(12, 16), EndTime = T(2) };
        Assert.Equal("12/15 22:00–12/16 02:00", TaskTimeline.TimeText(night, L));
        var same = new WorkTask { WorkDate = Work, StartDate = D(12, 16), StartTime = T(1), EndDate = D(12, 16), EndTime = T(2) };
        Assert.Equal("01:00–02:00", TaskTimeline.TimeText(same, L));
    }

    [Fact]
    public void 修改歷史的可讀文字_跨日時帶日期()
    {
        var values = new Dictionary<string, object?>
        {
            ["emp_no"] = "T001", ["work_date"] = "2026-12-15", ["start_date"] = "2026-12-15", ["start_time"] = "22:00",
            ["end_date"] = "2026-12-16", ["end_time"] = "02:00",
        };
        Assert.Equal("加班 小明 2026/12/15 12/15 22:00–12/16 02:00", AuditDiff.Display("overtimes", values, "小明"));
        values["end_date"] = "2026-12-15"; values["end_time"] = "23:00";
        Assert.Equal("加班 小明 2026/12/15 22:00–23:00", AuditDiff.Display("overtimes", values, "小明"));
    }

    // ---------- 休息規則、重疊 ----------

    [Fact]
    public void WorkWindows_夜班加班在隔天凌晨_接在班後面()
    {
        // 夜班 19:30–07:30 加上隔天 07:30–09:00 的加班（所屬日 12/15）
        var ot = TestOvertime.Make("E1", Work, T(7, 30), T(9), startOffsetDays: 1);
        Assert.Equal([new TimeSpanOnShift(1170, 1980)], BreakRule.WorkWindows(Night, [ot], []));
    }

    [Fact]
    public void 時間重疊_用日期時間比較_相接不算()
    {
        var (s1, e1) = TimeRange.Span(Work, T(22), D(12, 16), T(2));
        var (s2, e2) = TimeRange.Span(D(12, 16), T(1), D(12, 16), T(3));
        var (s3, e3) = TimeRange.Span(D(12, 16), T(2), D(12, 16), T(4));
        Assert.True(TimeRange.Overlaps(s1, e1, s2, e2));
        Assert.False(TimeRange.Overlaps(s1, e1, s3, e3));
    }

    [Fact]
    public void 工作沒填開始結束時間_驗證不通過()
    {
        var input = new Schedule.Web.Controllers.TaskInput { Date = Work, ItemCode = "CLEAN", EmpNos = ["E1"] };
        var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            input, new System.ComponentModel.DataAnnotations.ValidationContext(input), results, validateAllProperties: true));
        var names = results.SelectMany(r => r.MemberNames).ToHashSet();
        Assert.Superset(new HashSet<string> { "StartDate", "Start", "EndDate", "End" }, names);

        input.StartDate = input.EndDate = Work;
        input.Start = T(8);
        input.End = T(9);
        results.Clear();
        Assert.True(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            input, new System.ComponentModel.DataAnnotations.ValidationContext(input), results, validateAllProperties: true));
    }
}
