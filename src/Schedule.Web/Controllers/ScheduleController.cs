using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Controllers;

public record MonthRow(Employee Employee, Dictionary<DateOnly, Attendance> Days);
public record MonthGroup(string Title, List<MonthRow> Rows);

public class MonthViewModel
{
    public DateOnly First { get; init; }
    public DateOnly Last { get; init; }
    public DateOnly Today { get; init; }
    public List<MonthGroup> Groups { get; init; } = [];
    public Dictionary<string, AttendanceType> Types { get; init; } = [];
    public Dictionary<string, ShiftType> Shifts { get; init; } = [];
    /// <summary>每天輪休的班組（像紙本班表的「班別」列）。</summary>
    public Dictionary<DateOnly, string> RestingCrews { get; init; } = [];
    /// <summary>每人每天登記的加班時數合計。</summary>
    public Dictionary<(string EmpNo, DateOnly Date), decimal> OtHours { get; init; } = [];
    /// <summary>每人每天的請假紀錄。</summary>
    public Dictionary<(string EmpNo, DateOnly Date), List<Leave>> Leaves { get; init; } = [];
    public Dictionary<string, LeaveType> LeaveTypes { get; init; } = [];
    /// <summary>這個月的國定假日：日期 → 名稱。日期列變紅色。</summary>
    public Dictionary<DateOnly, string> Holidays { get; init; } = [];
    /// <summary>每人每天分配到的工作（依開始時間排好），一筆一行「時間 工作項目・機台（說明）」，滑鼠移到格子上時顯示。</summary>
    public Dictionary<(string EmpNo, DateOnly Date), List<string>> Tasks { get; init; } = [];
    /// <summary>每個格子點兩下的目標網址（後端依 CellTarget 算好，JS 只負責跳過去）。</summary>
    public Dictionary<(string EmpNo, DateOnly Date), string> CellUrls { get; init; } = [];
    public SetupStatus Setup { get; init; } = new(true, true, true, 0, false);
    public IEnumerable<DateOnly> Dates
    {
        get { for (var d = First; d <= Last; d = d.AddDays(1)) yield return d; }
    }
}

/// <summary>月班表：每人一列、每天一格。不用登入。</summary>
public class ScheduleController(AppDbContext db, TimeProvider clock, IStringLocalizer<SharedResource> L) : Controller
{
    public async Task<IActionResult> Index(int? year, int? month)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var first = new DateOnly(year ?? today.Year, month ?? today.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);

        var attendances = await db.Attendances
            .Where(a => a.WorkDate >= first && a.WorkDate <= last)
            .Include(a => a.Employee)
            .ToListAsync();
        var crews = await db.Crews.Include(c => c.Segments).Where(c => c.IsActive).OrderBy(c => c.Code).ToListAsync();
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var otHours = (await db.Overtimes.Where(o => o.WorkDate >= first && o.WorkDate <= last).ToListAsync())
            .GroupBy(o => (o.EmpNo, o.WorkDate))
            .ToDictionary(g => g.Key, g => g.Sum(OvertimeCalculator.Hours));
        var leaves = (await db.Leaves.Where(l => l.WorkDate >= first && l.WorkDate <= last).ToListAsync())
            .GroupBy(l => (l.EmpNo, l.WorkDate))
            .ToDictionary(g => g.Key, g => g.OrderBy(l => l.StartTime).ToList());

        // 工作分配：整個班的排前面，其餘依開始時間
        var tasks = (await db.Tasks.Where(t => t.WorkDate >= first && t.WorkDate <= last)
                .Include(t => t.Item).Include(t => t.Line).Include(t => t.Equipment).Include(t => t.Assignees)
                .AsSplitQuery().ToListAsync())
            .OrderBy(t => t.StartTime is null ? 0 : 1).ThenBy(t => t.StartDate).ThenBy(t => t.StartTime).ThenBy(t => t.Id)
            .SelectMany(t => t.Assignees.Select(x => (Key: (x.EmpNo, t.WorkDate),
                Text: $"{TaskTimeline.TimeText(t, L)} {TasksController.Label(t)}"
                    + (string.IsNullOrEmpty(t.Description) ? "" : L["（{0}）", t.Description].Value))))
            .GroupBy(x => x.Key)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Text).ToList());

        // 分組：依這個人「目前」的班組＋班別時段（X 日、X 夜…）。
        // 本月看今天（還沒到今天就看當月第一筆）；其他月份看當月最後一筆，月中調班組的人會排在新班組。
        var refDate = today >= first && today <= last ? today : last;
        var groups = attendances
            .GroupBy(a => a.EmpNo)
            .Select(g =>
            {
                var days = g.ToDictionary(a => a.WorkDate);
                var ordered = g.OrderBy(a => a.WorkDate).ToList();
                var upToRef = ordered.Where(a => a.WorkDate <= refDate).ToList();
                var basis = upToRef.Count > 0 ? upToRef : ordered;
                var current = basis[^1];
                var lastWork = basis.LastOrDefault(a => a.ShiftCode != null && a.CrewCode == current.CrewCode)
                    ?? ordered.FirstOrDefault(a => a.ShiftCode != null && a.CrewCode == current.CrewCode);
                var key = (Crew: current.CrewCode, Shift: lastWork?.ShiftCode ?? "");
                return (Key: key, Row: new MonthRow(g.First().Employee!, days));
            })
            .GroupBy(x => x.Key)
            .OrderBy(g => g.Key.Crew).ThenBy(g => g.Key.Shift)
            .Select(g => new MonthGroup(
                L["{0} 班　{1}", g.Key.Crew, shifts.TryGetValue(g.Key.Shift, out var s) ? LocalizedName.Of(s) : ""].Value,
                g.Select(x => x.Row).OrderBy(r => r.Employee.EmpNo).ToList()))
            .ToList();

        var resting = new Dictionary<DateOnly, string>();
        for (var d = first; d <= last; d = d.AddDays(1))
        {
            var day = d;
            resting[d] = string.Concat(crews
                .Where(c => c.Segments.Count > 0 && c.RuleType == Codes.RuleType.Cycle)
                .Where(c => RotationCalculator.Resolve(c, day) == DayKind.Off)
                .Select(c => c.Code));
        }

        // 點兩下的目標：休假的格子，登入後去新增加班（預填他整個班的到班～離班時間和休息，例如 07:30–19:30），其他去每日安排
        var loggedIn = User.Identity?.IsAuthenticated == true;
        var cellUrls = new Dictionary<(string, DateOnly), string>();
        foreach (var g in attendances.GroupBy(a => a.EmpNo))
        {
            var shiftDays = g.Select(a => (a.WorkDate, a.ShiftCode)).ToList();
            foreach (var a in g)
            {
                var tasksUrl = Url.Action("Index", "Today", new { date = a.WorkDate.ToString("yyyy-MM-dd") })!;
                var url = tasksUrl;
                if (CellTarget.For(a.AttendanceCode, loggedIn) == CellTargetKind.NewOvertime
                    && ShiftGuess.Nearest(shiftDays, a.WorkDate) is { } code && shifts.TryGetValue(code, out var shift))
                {
                    url = Url.Action("Create", "Overtime", new
                    {
                        emp = a.EmpNo, date = a.WorkDate.ToString("yyyy-MM-dd"),
                        start = shift.AttendStart.ToString("HH:mm"), end = shift.AttendEnd.ToString("HH:mm"),
                        @break = OvertimeCalculator.DefaultBreak(shift, shift.AttendStart, shift.AttendEnd)
                    })!;
                }
                cellUrls[(a.EmpNo, a.WorkDate)] = url;
            }
        }

        return View(new MonthViewModel
        {
            CellUrls = cellUrls,
            First = first, Last = last, Today = today, Groups = groups,
            Types = await db.AttendanceTypes.ToDictionaryAsync(t => t.Code),
            Shifts = shifts, RestingCrews = resting, OtHours = otHours, Leaves = leaves,
            LeaveTypes = await db.LeaveTypes.ToDictionaryAsync(t => t.Code),
            Tasks = tasks,
            Holidays = await db.Holidays.Where(h => h.HolidayDate >= first && h.HolidayDate <= last)
                .ToDictionaryAsync(h => h.HolidayDate, h => h.Name),
            Setup = await SetupStatus.LoadAsync(db)
        });
    }
}
