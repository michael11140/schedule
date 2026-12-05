using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Controllers;

public class LeaveInput
{
    [Display(Name = "人員")]
    public List<string> EmpNos { get; set; } = [];

    [Display(Name = "假別")]
    public string? LeaveCode { get; set; }

    [Display(Name = "從"), Required(ErrorMessage = "請選日期")]
    public DateOnly? From { get; set; }

    [Display(Name = "到")]
    public DateOnly? To { get; set; }

    /// <summary>true = 整天（整個班）；false = 只請幾個小時（只能選一天）。</summary>
    public bool WholeDay { get; set; } = true;

    [Display(Name = "開始")]
    public TimeOnly? Start { get; set; }

    [Display(Name = "結束")]
    public TimeOnly? End { get; set; }

    [Display(Name = "備註"), StringLength(200)]
    public string? Note { get; set; }
}

public record LeaveRow(Leave Leave, string Name, LeaveType? Type, string ShiftName, decimal Hours, bool FullDay);
public record LeaveTotalRow(string EmpNo, string Name, Dictionary<string, decimal> ByType)
{
    public decimal Total => ByType.Values.Sum();
}

public class LeavePageModel
{
    public DateOnly First { get; init; }
    public string? Emp { get; init; }
    public LeaveInput Input { get; init; } = new();
    public List<LeaveType> Types { get; init; } = [];
    public List<LeaveRow> Rows { get; init; } = [];
    public List<LeaveTotalRow> Totals { get; init; } = [];
    public List<(string EmpNo, string Name)> People { get; init; } = [];
}

/// <summary>
/// 登記請假：選人、假別、日期，整天或只請幾個小時。
/// 請假只能請在上班日、班別的到班～離班之內；請滿整個班時，那天的出勤狀態改成「請假」。
/// </summary>
[Authorize]
public class LeaveController(AppDbContext db, TimeProvider clock) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
    /// <summary>一次最多登記幾天，避免手誤選到一整年。</summary>
    private const int MaxDays = 62;

    public async Task<IActionResult> Index(int? year, int? month, string? emp)
    {
        var first = new DateOnly(year ?? Today.Year, month ?? Today.Month, 1);
        var date = first.Year == Today.Year && first.Month == Today.Month ? Today : first;
        return View(await BuildPage(first, emp, new LeaveInput { From = date, To = date }));
    }

    /// <summary>表單用（JSON）：所有在職人員在這天的班別、到班離班與休息時間、已請的假。</summary>
    public async Task<IActionResult> DayInfo(DateOnly? date)
    {
        var day = date ?? Today;
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var types = await db.AttendanceTypes.ToDictionaryAsync(t => t.Code);
        var leaveTypes = await db.LeaveTypes.ToDictionaryAsync(t => t.Code);
        var employees = await db.Employees.Where(e => e.IsActive).OrderBy(e => e.EmpNo).ToListAsync();
        var attendances = await db.Attendances
            .Where(a => a.WorkDate == day && a.Employee!.IsActive)
            .Include(a => a.Leaves)
            .ToDictionaryAsync(a => a.EmpNo);
        static string T(TimeOnly t) => t.ToString("HH:mm");

        return Json(employees.Select(e =>
        {
            if (!attendances.TryGetValue(e.EmpNo, out var a))
                return new
                {
                    empNo = e.EmpNo, name = e.Name, hasSchedule = false, label = "這天沒有班表", color = "",
                    working = false, start = (string?)null, end = (string?)null, breaks = Array.Empty<string[]>(),
                    taken = Array.Empty<string>()
                };
            var look = DayLook.Of(a, shifts, types);
            var shift = a.ShiftCode is { } sc ? shifts.GetValueOrDefault(sc) : null;
            var canLeave = a.AttendanceCode == Codes.Attendance.Work && shift is not null;
            return new
            {
                empNo = e.EmpNo, name = e.Name, hasSchedule = true, label = look.Name, color = look.Color,
                working = canLeave,
                start = canLeave ? T(shift!.AttendStart) : null,
                end = canLeave ? T(shift!.AttendEnd) : null,
                breaks = canLeave ? Breaks(shift!) : [],
                taken = a.Leaves.OrderBy(l => l.StartTime).Select(l =>
                    $"{leaveTypes.GetValueOrDefault(l.LeaveCode)?.Name ?? l.LeaveCode} {T(l.StartTime)}–{T(l.EndTime)}").ToArray()
            };
        }));
    }

    private static string[][] Breaks(ShiftType s)
    {
        var list = new List<string[]>();
        if (s.Break1Start is { } a && s.Break1End is { } b) list.Add([a.ToString("HH:mm"), b.ToString("HH:mm")]);
        if (s.Break2Start is { } c && s.Break2End is { } d) list.Add([c.ToString("HH:mm"), d.ToString("HH:mm")]);
        return list.ToArray();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Input")] LeaveInput input)
    {
        var from = input.From ?? Today;
        var to = input.WholeDay ? input.To ?? from : from;
        input.To = to;
        var first = new DateOnly(from.Year, from.Month, 1);

        if (input.EmpNos.Count == 0) ModelState.AddModelError("Input.EmpNos", "請至少選一個人");
        var type = input.LeaveCode is { } code ? await db.LeaveTypes.FindAsync(code) : null;
        if (type is null || !type.IsActive) ModelState.AddModelError("Input.LeaveCode", "請選假別");
        if (to < from) ModelState.AddModelError("Input.To", "結束日期不能早於開始日期");
        else if (to.DayNumber - from.DayNumber + 1 > MaxDays) ModelState.AddModelError("Input.To", $"一次最多登記 {MaxDays} 天");
        if (!input.WholeDay)
        {
            if (input.Start is null) ModelState.AddModelError("Input.Start", "請填開始時間");
            if (input.End is null) ModelState.AddModelError("Input.End", "請填結束時間");
            CheckTimes(input.Start, input.End, "Input.");
        }
        if (!ModelState.IsValid) return View("Index", await BuildPage(first, null, input));

        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var attTypes = await db.AttendanceTypes.ToDictionaryAsync(t => t.Code);
        var attendances = await db.Attendances
            .Where(a => a.WorkDate >= from && a.WorkDate <= to && input.EmpNos.Contains(a.EmpNo))
            .Include(a => a.Employee).Include(a => a.Leaves)
            .ToDictionaryAsync(a => (a.EmpNo, a.WorkDate));
        var names = await db.Employees.Where(e => input.EmpNos.Contains(e.EmpNo)).ToDictionaryAsync(e => e.EmpNo, e => e.Name);
        string Name(string empNo) => names.GetValueOrDefault(empNo, empNo);
        var singleDay = from == to;

        var plan = new List<(Attendance A, ShiftType Shift, TimeOnly Start, TimeOnly End)>();
        var skipped = 0;
        foreach (var empNo in input.EmpNos)
        {
            var count = 0;
            for (var d = from; d <= to; d = d.AddDays(1))
            {
                if (!attendances.TryGetValue((empNo, d), out var a))
                {
                    if (singleDay) ModelState.AddModelError("", $"{Name(empNo)} 在 {d:M/d} 還沒有班表，請先產生班表。");
                    else skipped++;
                    continue;
                }
                var shift = a.ShiftCode is { } sc ? shifts.GetValueOrDefault(sc) : null;
                if (a.AttendanceCode != Codes.Attendance.Work || shift is null)
                {
                    // 一段日期裡的休息日、已整天請假的日子直接跳過；只選一天時告訴使用者
                    if (singleDay)
                        ModelState.AddModelError("", $"{Name(empNo)} 在 {d:M/d} 是「{DayLook.Of(a, shifts, attTypes).Name}」，不是上班日，不用請假。");
                    else skipped++;
                    continue;
                }
                var start = input.WholeDay ? shift.AttendStart : input.Start!.Value;
                var end = input.WholeDay ? shift.AttendEnd : input.End!.Value;
                if (!LeaveCalculator.Within(shift, start, end))
                {
                    ModelState.AddModelError("", $"{Name(empNo)} 在 {d:M/d} 上{shift.Name} {shift.AttendStart:HH\\:mm}–{shift.AttendEnd:HH\\:mm}，請假時間要在這段之內。");
                    continue;
                }
                if (a.Leaves.Any(l => Overlaps(shift, l.StartTime, l.EndTime, start, end)))
                {
                    ModelState.AddModelError("", $"{Name(empNo)} 在 {d:M/d} 已經有和這段重疊的請假。");
                    continue;
                }
                plan.Add((a, shift, start, end));
                count++;
            }
            if (count == 0 && !singleDay && ModelState.IsValid)
                ModelState.AddModelError("", $"{Name(empNo)} 在 {from:M/d}–{to:M/d} 沒有可以請假的上班日。");
        }
        if (!ModelState.IsValid) return View("Index", await BuildPage(first, null, input));

        var now = DateTime.UtcNow;
        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        foreach (var (a, shift, start, end) in plan)
        {
            var leave = new Leave
            {
                EmpNo = a.EmpNo, WorkDate = a.WorkDate, LeaveCode = type!.Code,
                StartTime = start, EndTime = end, Note = note, CreatedAt = now, UpdatedAt = now
            };
            db.Leaves.Add(leave);
            a.Leaves.Add(leave);
            SyncFullDay(a, shift, now);
        }
        await db.SaveChangesAsync();

        var hours = plan.Sum(p => LeaveCalculator.Hours(p.Shift, p.Start, p.End));
        var people = plan.Select(p => p.A.EmpNo).Distinct().Count();
        TempData["Message"] = $"已登記{type!.Name}：{people} 人、共 {plan.Count} 天次、{OvertimeCalculator.Format(hours)} 小時。"
            + (skipped > 0 ? $"（跳過 {skipped} 個休息日或沒有班表的日子）" : "");
        return RedirectToAction(nameof(Index), new { year = from.Year, month = from.Month });
    }

    public async Task<IActionResult> Edit(int id)
    {
        var leave = await Load(id);
        if (leave is null) return NotFound();
        ViewBag.Leave = leave;
        ViewBag.Shift = await ShiftOf(leave.Attendance!);
        ViewBag.Types = await TypesFor(leave.LeaveCode);
        return View(new LeaveInput
        {
            EmpNos = [leave.EmpNo], LeaveCode = leave.LeaveCode, From = leave.WorkDate, To = leave.WorkDate,
            WholeDay = false, Start = leave.StartTime, End = leave.EndTime, Note = leave.Note
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, LeaveInput input)
    {
        var leave = await Load(id);
        if (leave is null) return NotFound();
        var a = leave.Attendance!;
        var shift = await ShiftOf(a);

        ModelState.Remove(nameof(LeaveInput.From));
        var type = input.LeaveCode is { } code ? await db.LeaveTypes.FindAsync(code) : null;
        if (type is null) ModelState.AddModelError(nameof(input.LeaveCode), "請選假別");
        if (input.Start is null) ModelState.AddModelError(nameof(input.Start), "請填開始時間");
        if (input.End is null) ModelState.AddModelError(nameof(input.End), "請填結束時間");
        CheckTimes(input.Start, input.End, "");
        if (ModelState.IsValid && shift is not null)
        {
            var (s, e) = (input.Start!.Value, input.End!.Value);
            if (!LeaveCalculator.Within(shift, s, e))
                ModelState.AddModelError("", $"請假時間要在{shift.Name} {shift.AttendStart:HH\\:mm}–{shift.AttendEnd:HH\\:mm} 之內。");
            else if (a.Leaves.Any(l => l.Id != id && Overlaps(shift, l.StartTime, l.EndTime, s, e)))
                ModelState.AddModelError("", "和同一天的其他請假時間重疊。");
        }
        if (!ModelState.IsValid)
        {
            ViewBag.Leave = leave;
            ViewBag.Shift = shift;
            ViewBag.Types = await TypesFor(leave.LeaveCode);
            return View(input);
        }

        var now = DateTime.UtcNow;
        leave.LeaveCode = type!.Code;
        leave.StartTime = input.Start!.Value;
        leave.EndTime = input.End!.Value;
        leave.Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        leave.UpdatedAt = now;
        if (shift is not null) SyncFullDay(a, shift, now);
        await db.SaveChangesAsync();

        TempData["Message"] = $"已修改 {a.Employee!.Name} {leave.WorkDate:M/d} 的請假。";
        return RedirectToAction(nameof(Index), new { year = leave.WorkDate.Year, month = leave.WorkDate.Month });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var leave = await Load(id);
        if (leave is null) return NotFound();
        var a = leave.Attendance!;
        db.Leaves.Remove(leave);
        a.Leaves.Remove(leave);
        if (await ShiftOf(a) is { } shift) SyncFullDay(a, shift, DateTime.UtcNow);
        await db.SaveChangesAsync();

        TempData["Message"] = $"已刪除 {a.Employee!.Name} {leave.WorkDate:M/d} {leave.StartTime:HH\\:mm}–{leave.EndTime:HH\\:mm} 的請假。";
        return RedirectToAction(nameof(Index), new { year = leave.WorkDate.Year, month = leave.WorkDate.Month });
    }

    /// <summary>
    /// 請滿整個班 → 出勤狀態改成「請假」並標成手動（重新產生班表不會蓋掉）；
    /// 不再是整天（刪掉或改短）→ 改回「上班」，取消手動。班別時段一直保留。
    /// </summary>
    private static void SyncFullDay(Attendance a, ShiftType shift, DateTime now)
    {
        var full = LeaveCalculator.IsFullDay(shift, a.Leaves);
        if (full && a.AttendanceCode == Codes.Attendance.Work)
        {
            a.AttendanceCode = Codes.Attendance.Leave;
            a.IsManual = true;
            a.UpdatedAt = now;
        }
        else if (!full && a.AttendanceCode == Codes.Attendance.Leave)
        {
            a.AttendanceCode = Codes.Attendance.Work;
            a.IsManual = false;
            a.UpdatedAt = now;
        }
    }

    public static bool Overlaps(ShiftType shift, TimeOnly s1, TimeOnly e1, TimeOnly s2, TimeOnly e2)
    {
        var (a1, b1) = LeaveCalculator.LeaveSpan(shift, s1, e1);
        var (a2, b2) = LeaveCalculator.LeaveSpan(shift, s2, e2);
        return a1 < b2 && a2 < b1;
    }

    /// <summary>以 15 分鐘為單位，開始不能等於結束。</summary>
    private void CheckTimes(TimeOnly? start, TimeOnly? end, string prefix)
    {
        if (start is { } s && (s.Minute % 15 != 0 || s.Second != 0))
            ModelState.AddModelError(prefix + "Start", "開始時間的分鐘只能選 00、15、30、45");
        if (end is { } e && (e.Minute % 15 != 0 || e.Second != 0))
            ModelState.AddModelError(prefix + "End", "結束時間的分鐘只能選 00、15、30、45");
        if (start is { } s0 && end is { } e0 && s0 == e0)
            ModelState.AddModelError(prefix + "End", "開始和結束不能相同");
    }

    private Task<Leave?> Load(int id) => db.Leaves
        .Include(l => l.Attendance).ThenInclude(a => a!.Employee)
        .Include(l => l.Attendance).ThenInclude(a => a!.Leaves)
        .FirstOrDefaultAsync(l => l.Id == id);

    private async Task<ShiftType?> ShiftOf(Attendance a) =>
        a.ShiftCode is { } sc ? await db.ShiftTypes.FindAsync(sc) : null;

    /// <summary>可選的假別：使用中的，加上這筆原本的（即使已停用）。</summary>
    private Task<List<LeaveType>> TypesFor(string? current) => db.LeaveTypes
        .Where(t => t.IsActive || t.Code == current).OrderBy(t => t.Code == Codes.Attendance.Leave).ThenBy(t => t.Code).ToListAsync();

    private async Task<LeavePageModel> BuildPage(DateOnly first, string? emp, LeaveInput input)
    {
        var last = first.AddMonths(1).AddDays(-1);
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var leaveTypes = await db.LeaveTypes.ToDictionaryAsync(t => t.Code);

        var leaves = await db.Leaves
            .Where(l => l.WorkDate >= first && l.WorkDate <= last)
            .Include(l => l.Attendance).ThenInclude(a => a!.Employee)
            .ToListAsync();
        var names = await db.Attendances.Where(a => a.WorkDate >= first && a.WorkDate <= last)
            .Select(a => new { a.EmpNo, a.Employee!.Name }).Distinct().ToListAsync();

        decimal HoursOf(Leave l) => LeaveCalculator.Hours(
            l.Attendance?.ShiftCode is { } sc ? shifts.GetValueOrDefault(sc) : null, l.StartTime, l.EndTime);

        var mine = leaves.Where(l => string.IsNullOrEmpty(emp) || l.EmpNo == emp).ToList();
        var rows = mine
            .OrderByDescending(l => l.WorkDate).ThenBy(l => l.EmpNo).ThenBy(l => l.StartTime)
            .Select(l =>
            {
                var shift = l.Attendance?.ShiftCode is { } sc ? shifts.GetValueOrDefault(sc) : null;
                return new LeaveRow(l, l.Attendance?.Employee?.Name ?? l.EmpNo, leaveTypes.GetValueOrDefault(l.LeaveCode),
                    shift?.Name ?? "", HoursOf(l), l.Attendance?.AttendanceCode == Codes.Attendance.Leave);
            })
            .ToList();

        var totals = mine.GroupBy(l => l.EmpNo)
            .Select(g => new LeaveTotalRow(g.Key, g.First().Attendance?.Employee?.Name ?? g.Key,
                g.GroupBy(l => l.LeaveCode).ToDictionary(t => t.Key, t => t.Sum(HoursOf))))
            .OrderByDescending(t => t.Total)
            .ToList();

        return new LeavePageModel
        {
            First = first, Emp = emp, Input = input, Rows = rows, Totals = totals,
            Types = leaveTypes.Values.Where(t => t.IsActive).OrderBy(t => t.Code == Codes.Attendance.Leave).ThenBy(t => t.Code).ToList(),
            People = names.OrderBy(n => n.EmpNo).Select(n => (n.EmpNo, n.Name)).ToList()
        };
    }
}
