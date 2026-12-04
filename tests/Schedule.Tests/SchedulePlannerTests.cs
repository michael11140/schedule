using Schedule.Web.Data.Entities;
using Schedule.Web.Services;
using static Schedule.Tests.RotationCalculatorTests;

namespace Schedule.Tests;

/// <summary>使用 RotationCalculatorTests 的虛構班組 A/B/C；班別用虛構代碼 DAY / NIGHT。</summary>
public class SchedulePlannerTests
{
    private static readonly Dictionary<string, Crew> Crews = new()
    {
        ["A"] = A,
        ["B"] = B,
        ["C"] = C
    };

    [Fact]
    public void Plan_UsesPeriodShiftAndSwitchesCrewOnStartDate()
    {
        var periods = new[]
        {
            new EmployeeCrew { EmpNo = "E1", StartDate = D(1), EndDate = D(3), CrewCode = "A", ShiftCode = "DAY" },
            new EmployeeCrew { EmpNo = "E1", StartDate = D(4), CrewCode = "B", ShiftCode = "NIGHT" }
        };

        var plan = SchedulePlanner.Plan(periods, Crews, D(1), D(5));

        Assert.Equal(["OFF", "WORK", "WORK", "WORK", "WORK"], plan.Select(p => p.AttendanceCode));
        Assert.Equal(["A", "A", "A", "B", "B"], plan.Select(p => p.CrewCode));
        Assert.Equal([null, "DAY", "DAY", "NIGHT", "NIGHT"], plan.Select(p => p.ShiftCode));
    }

    [Fact]
    public void Plan_SkipsDaysWithoutPeriod()
    {
        var periods = new[] { new EmployeeCrew { EmpNo = "E1", StartDate = D(10), CrewCode = "A", ShiftCode = "DAY" } };
        var plan = SchedulePlanner.Plan(periods, Crews, D(1), D(12));
        Assert.Equal(3, plan.Count);
    }

    [Fact]
    public void Merge_KeepsPastAndManualDays_UpdatesFutureAutoDays()
    {
        var today = D(3);
        var existing = new List<Attendance>
        {
            new() { EmpNo = "E1", WorkDate = D(2), CrewCode = "A", AttendanceCode = "OFF" },                  // 過去：不動
            new() { EmpNo = "E1", WorkDate = D(3), CrewCode = "A", AttendanceCode = "OFF", IsManual = true }, // 手動：不動
            new() { EmpNo = "E1", WorkDate = D(4), CrewCode = "A", AttendanceCode = "OFF" },                  // 未來自動：更新
            new() { EmpNo = "E1", WorkDate = D(9), CrewCode = "A", AttendanceCode = "WORK" },                 // 規則已無：刪除
        };
        var planned = new List<PlannedDay>
        {
            new("E1", D(2), "A", "DAY", "WORK"),
            new("E1", D(3), "A", "DAY", "WORK"),
            new("E1", D(4), "A", "DAY", "WORK"),
            new("E1", D(5), "A", "DAY", "WORK"),                                                               // 沒資料：新增
        };

        var r = SchedulePlanner.Merge(planned, existing, ["E1"], D(1), D(30), today);

        Assert.Equal([D(5)], r.Inserts.Select(a => a.WorkDate));
        Assert.Equal([D(4)], r.Updates.Select(a => a.WorkDate));
        Assert.Equal([D(9)], r.Deletes.Select(a => a.WorkDate));
        Assert.Equal("OFF", existing[0].AttendanceCode);
        Assert.Equal("OFF", existing[1].AttendanceCode);
        Assert.Equal("WORK", existing[2].AttendanceCode);
    }
}
