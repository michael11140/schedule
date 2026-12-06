using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>系統依規則算出的一天班表（尚未寫入資料庫）。</summary>
public record PlannedDay(string EmpNo, DateOnly Date, string CrewCode, string? ShiftCode, string AttendanceCode);

public record MergeResult(List<Attendance> Inserts, List<Attendance> Updates, List<Attendance> Deletes);

/// <summary>
/// 產生班表的純邏輯：
/// 1. Plan：依人員班組期間＋班組排法，算出每人每天的班；國定假日那天，班別「國定假日不出勤」的上班日改成國定假日。
/// 2. Merge：跟資料庫現有的出勤比對，決定新增、更新、刪除哪些。
///    規則：沒有資料的日子一律補上；已有資料的日子，只有「今天以後」而且「沒手動改過」才會被覆蓋。
/// </summary>
public static class SchedulePlanner
{
    public static List<PlannedDay> Plan(
        IEnumerable<EmployeeCrew> periods,
        IReadOnlyDictionary<string, Crew> crews,
        DateOnly from, DateOnly to,
        IReadOnlySet<DateOnly>? holidays = null,
        IReadOnlySet<string>? offOnHolidays = null)
    {
        var result = new List<PlannedDay>();
        foreach (var byEmp in periods.GroupBy(p => p.EmpNo))
        {
            for (var d = from; d <= to; d = d.AddDays(1))
            {
                var period = byEmp.FirstOrDefault(p => p.Covers(d));
                if (period is null) continue; // 這天不屬於任何班組（還沒到職、已調離…）

                var kind = RotationCalculator.Resolve(crews[period.CrewCode], d);
                var (code, shift) = kind == DayKind.Off ? (Codes.Attendance.Off, (string?)null)
                    : holidays?.Contains(d) == true && offOnHolidays?.Contains(period.ShiftCode) == true
                        ? (Codes.Attendance.Holiday, (string?)null)
                        : (Codes.Attendance.Work, period.ShiftCode);
                result.Add(new PlannedDay(period.EmpNo, d, period.CrewCode, shift, code));
            }
        }
        return result;
    }

    public static MergeResult Merge(
        IEnumerable<PlannedDay> planned,
        IEnumerable<Attendance> existing,
        IEnumerable<string> empNos,
        DateOnly from, DateOnly to,
        DateOnly today)
    {
        var current = existing.ToDictionary(a => (a.EmpNo, a.WorkDate));
        var plannedKeys = new HashSet<(string, DateOnly)>();
        var inserts = new List<Attendance>();
        var updates = new List<Attendance>();
        var deletes = new List<Attendance>();

        foreach (var p in planned)
        {
            plannedKeys.Add((p.EmpNo, p.Date));
            if (!current.TryGetValue((p.EmpNo, p.Date), out var a))
            {
                inserts.Add(new Attendance
                {
                    EmpNo = p.EmpNo, WorkDate = p.Date, CrewCode = p.CrewCode,
                    ShiftCode = p.ShiftCode, AttendanceCode = p.AttendanceCode
                });
                continue;
            }
            if (!CanOverwrite(a, today)) continue;
            if (a.CrewCode == p.CrewCode && a.ShiftCode == p.ShiftCode && a.AttendanceCode == p.AttendanceCode)
                continue;
            a.CrewCode = p.CrewCode;
            a.ShiftCode = p.ShiftCode;
            a.AttendanceCode = p.AttendanceCode;
            updates.Add(a);
        }

        // 規則算不出來（例如人調離、期間結束）的未來日子：沒手動改過的就刪掉。
        var emps = empNos.ToHashSet();
        foreach (var a in current.Values)
        {
            if (!emps.Contains(a.EmpNo) || a.WorkDate < from || a.WorkDate > to) continue;
            if (plannedKeys.Contains((a.EmpNo, a.WorkDate))) continue;
            if (CanOverwrite(a, today)) deletes.Add(a);
        }

        return new MergeResult(inserts, updates, deletes);
    }

    private static bool CanOverwrite(Attendance a, DateOnly today) => a.WorkDate >= today && !a.IsManual;
}
