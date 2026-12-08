using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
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

    [Display(Name = "開始日期"), Required(ErrorMessage = "請選開始日期")]
    public DateOnly? From { get; set; }

    [Display(Name = "結束日期")]
    public DateOnly? To { get; set; }

    [Display(Name = "開始時間")]
    public TimeOnly? Start { get; set; }

    [Display(Name = "結束時間")]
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
    /// <summary>「新增請假」預設的日期：看本月時是今天，看其他月份時是那個月 1 號。</summary>
    public DateOnly NewDate { get; init; }
    public string? Emp { get; init; }
    public LeaveInput Input { get; init; } = new();
    public List<LeaveType> Types { get; init; } = [];
    public List<LeaveRow> Rows { get; init; } = [];
    public List<LeaveTotalRow> Totals { get; init; } = [];
    public List<(string EmpNo, string Name)> People { get; init; } = [];
}

/// <summary>
/// 登記請假：選人、假別，再選「開始日期＋時間 ～ 結束日期＋時間」一段連續的時間。
/// 系統依每個上班日的班切成每天一筆（休息日、休息時間、班外的時間不算）；請滿整個班時，那天的出勤狀態改成「請假」。
/// </summary>
[Authorize(Policy = Roles.EditorPolicy)]
public class LeaveController(AppDbContext db, TimeProvider clock) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
    /// <summary>一次最多登記幾天，避免手誤選到一整年。</summary>
    private const int MaxDays = 62;

    /// <summary>清單不用登入（只看不改）；新增、修改、刪除才要登入。</summary>
    [AllowAnonymous]
    public async Task<IActionResult> Index(int? year, int? month, string? emp)
    {
        var first = new DateOnly(year ?? Today.Year, month ?? Today.Month, 1);
        var date = first.Year == Today.Year && first.Month == Today.Month ? Today : first;
        return View(await BuildPage(first, emp, new LeaveInput { From = date, To = date }));
    }

    /// <summary>新增請假的表單頁；date 是預設的開始日期（從列表頁帶過來）。</summary>
    public async Task<IActionResult> Create(DateOnly? date)
    {
        var d = date ?? Today;
        return View(await BuildPage(new DateOnly(d.Year, d.Month, 1), null, new LeaveInput { From = d, To = d }));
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
                    empNo = e.EmpNo, name = e.Name, hasSchedule = false, label = L["這天沒有班表"].Value, color = "",
                    working = false, start = (string?)null, end = (string?)null, breaks = Array.Empty<string[]>(),
                    taken = Array.Empty<string>()
                };
            var look = DayLook.Of(a, shifts, types, L);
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
                    $"{LocalizedName.Of(leaveTypes.GetValueOrDefault(l.LeaveCode), l.LeaveCode)} {T(l.StartTime)}–{T(l.EndTime)}").ToArray()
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
        var to = input.To ?? from;
        input.To = to;
        var first = new DateOnly(from.Year, from.Month, 1);

        if (input.EmpNos.Count == 0) ModelState.AddModelError("Input.EmpNos", L["請至少選一個人"].Value);
        var type = input.LeaveCode is { } code ? await db.LeaveTypes.FindAsync(code) : null;
        if (type is null || !type.IsActive) ModelState.AddModelError("Input.LeaveCode", L["請選假別"].Value);
        if (input.Start is null) ModelState.AddModelError("Input.Start", L["請填開始時間"].Value);
        if (input.End is null) ModelState.AddModelError("Input.End", L["請填結束時間"].Value);
        CheckTimes(input.Start, input.End, "Input.", allowSame: from != to);
        if (input.Start is { } s0 && input.End is { } e0)
        {
            var span = to.ToDateTime(e0) - from.ToDateTime(s0);
            if (span <= TimeSpan.Zero) ModelState.AddModelError("Input.End", L["結束要晚於開始"].Value);
            else if (span.TotalDays > MaxDays) ModelState.AddModelError("Input.To", L["一次最多登記 {0} 天", MaxDays].Value);
        }
        if (!ModelState.IsValid) return View("Create", await BuildPage(first, null, input));

        var startAt = from.ToDateTime(input.Start!.Value);
        var endAt = to.ToDateTime(input.End!.Value);
        // 前一天的夜班可能跨到開始那天，所以從前一天開始找
        var searchFrom = from.AddDays(-1);
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var attendances = await db.Attendances
            .Where(a => a.WorkDate >= searchFrom && a.WorkDate <= to && input.EmpNos.Contains(a.EmpNo))
            .Include(a => a.Employee).Include(a => a.Leaves)
            .ToListAsync();
        var names = await db.Employees.Where(e => input.EmpNos.Contains(e.EmpNo)).ToDictionaryAsync(e => e.EmpNo, e => e.Name);
        string Name(string empNo) => names.GetValueOrDefault(empNo, empNo);

        var plan = new List<(Attendance A, ShiftType Shift, TimeOnly Start, TimeOnly End)>();
        foreach (var empNo in input.EmpNos)
        {
            // 只有上班日能請假：休息日、已經整天請假的日子不在裡面
            var workDays = attendances
                .Where(a => a.EmpNo == empNo && a.AttendanceCode == Codes.Attendance.Work
                    && a.ShiftCode is { } sc && shifts.ContainsKey(sc))
                .ToDictionary(a => a.WorkDate);
            var pieces = LeaveCalculator.Split(startAt, endAt,
                workDays.Values.Select(a => (a.WorkDate, shifts[a.ShiftCode!])));
            if (pieces.Count == 0)
            {
                ModelState.AddModelError("", L["{0} 在 {1}～{2} 沒有要上班的時間，不用請假。", Name(empNo), DateText.ShortDateTime(startAt), DateText.ShortDateTime(endAt)].Value);
                continue;
            }
            foreach (var (date, start, end) in pieces)
            {
                var a = workDays[date];
                var shift = shifts[a.ShiftCode!];
                // 先用班別時間軸比對；再用實際時間點比對前後一天（跨夜）
                var hit = a.Leaves.FirstOrDefault(l => Overlaps(shift, l.StartTime, l.EndTime, start, end))
                    ?? await OverlapChecker.FindLeave(db, empNo, date, start, end);
                if (hit is not null)
                    ModelState.AddModelError("Input.Start", OverlapChecker.Message(L, Name(empNo), date, hit));
                else
                    plan.Add((a, shift, start, end));
            }
        }
        if (!ModelState.IsValid) return View("Create", await BuildPage(first, null, input));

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
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (OverlapChecker.IsOverlapViolation(ex))
        {
            // 併發：檢查之後、存檔之前別人剛登記了重疊的時段
            db.ChangeTracker.Clear();
            string? message = null;
            foreach (var (a, _, start, end) in plan)
                if (await OverlapChecker.FindLeave(db, a.EmpNo, a.WorkDate, start, end) is { } hit)
                {
                    message = OverlapChecker.Message(L, Name(a.EmpNo), a.WorkDate, hit);
                    break;
                }
            ModelState.AddModelError("Input.Start", message ?? L["時段和已登記的請假重疊，請重新整理後再試"].Value);
            return View("Create", await BuildPage(first, null, input));
        }

        var hours = plan.Sum(p => LeaveCalculator.Hours(p.Shift, p.Start, p.End));
        var people = plan.Select(p => p.A.EmpNo).Distinct().Count();
        TempData["Message"] = L["已登記{0} {1}～{2}：{3} 人、依每天的班切成 {4} 筆，共 {5} 小時（休息日和休息時間不算）。",
            LocalizedName.Of(type!), DateText.ShortDateTime(startAt), DateText.ShortDateTime(endAt), people, plan.Count, OvertimeCalculator.Format(hours)].Value;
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
            Start = leave.StartTime, End = leave.EndTime, Note = leave.Note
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
        if (type is null) ModelState.AddModelError(nameof(input.LeaveCode), L["請選假別"].Value);
        if (input.Start is null) ModelState.AddModelError(nameof(input.Start), L["請填開始時間"].Value);
        if (input.End is null) ModelState.AddModelError(nameof(input.End), L["請填結束時間"].Value);
        CheckTimes(input.Start, input.End, "");
        if (ModelState.IsValid && shift is not null)
        {
            var (s, e) = (input.Start!.Value, input.End!.Value);
            if (!LeaveCalculator.Within(shift, s, e))
                ModelState.AddModelError(nameof(input.Start), L["請假時間要在{0} {1} 之內。", LocalizedName.Of(shift), TaskTimeline.Range(shift.AttendStart, shift.AttendEnd)].Value);
            else
            {
                var hit = a.Leaves.FirstOrDefault(l => l.Id != id && Overlaps(shift, l.StartTime, l.EndTime, s, e))
                    ?? await OverlapChecker.FindLeave(db, leave.EmpNo, leave.WorkDate, s, e, id);
                if (hit is not null)
                    ModelState.AddModelError(nameof(input.Start), OverlapChecker.Message(L, a.Employee!.Name, leave.WorkDate, hit));
            }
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
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (OverlapChecker.IsOverlapViolation(ex))
        {
            db.ChangeTracker.Clear();
            var message = await OverlapChecker.FindLeave(db, leave.EmpNo, leave.WorkDate, input.Start!.Value, input.End!.Value, id) is { } other
                ? OverlapChecker.Message(L, a.Employee!.Name, leave.WorkDate, other)
                : L["時段和已登記的請假重疊，請重新整理後再試"].Value;
            ModelState.AddModelError(nameof(input.Start), message);
            leave = (await Load(id))!;
            ViewBag.Leave = leave;
            ViewBag.Shift = shift;
            ViewBag.Types = await TypesFor(leave.LeaveCode);
            return View(input);
        }

        TempData["Message"] = L["已修改 {0} {1} 的請假。", a.Employee!.Name, DateText.ShortDate(leave.WorkDate)].Value;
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

        TempData["Message"] = L["已刪除 {0} {1} {2} 的請假。", a.Employee!.Name, DateText.ShortDate(leave.WorkDate), TaskTimeline.Range(leave.StartTime, leave.EndTime)].Value;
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

    private IStringLocalizer<SharedResource> L => HttpContext.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();

    public static bool Overlaps(ShiftType shift, TimeOnly s1, TimeOnly e1, TimeOnly s2, TimeOnly e2)
    {
        var (a1, b1) = LeaveCalculator.LeaveSpan(shift, s1, e1);
        var (a2, b2) = LeaveCalculator.LeaveSpan(shift, s2, e2);
        return a1 < b2 && a2 < b1;
    }

    /// <summary>以 15 分鐘為單位，開始不能等於結束。</summary>
    private void CheckTimes(TimeOnly? start, TimeOnly? end, string prefix, bool allowSame = false)
    {
        foreach (var p in TimeInputRules.Check(start, end, 15, allowSame))
            switch (p)
            {
                case TimeInputRules.Problem.StartNotOnStep: ModelState.AddModelError(prefix + "Start", L["開始時間的分鐘只能選 00、15、30、45"].Value); break;
                case TimeInputRules.Problem.EndNotOnStep: ModelState.AddModelError(prefix + "End", L["結束時間的分鐘只能選 00、15、30、45"].Value); break;
                case TimeInputRules.Problem.StartEqualsEnd: ModelState.AddModelError(prefix + "End", L["開始和結束不能相同"].Value); break;
            }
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
                    LocalizedName.Of(shift, ""), HoursOf(l), l.Attendance?.AttendanceCode == Codes.Attendance.Leave);
            })
            .ToList();

        var totals = mine.GroupBy(l => l.EmpNo)
            .Select(g => new LeaveTotalRow(g.Key, g.First().Attendance?.Employee?.Name ?? g.Key,
                g.GroupBy(l => l.LeaveCode).ToDictionary(t => t.Key, t => t.Sum(HoursOf))))
            .OrderByDescending(t => t.Total)
            .ToList();

        return new LeavePageModel
        {
            First = first, NewDate = first.Year == Today.Year && first.Month == Today.Month ? Today : first,
            Emp = emp, Input = input, Rows = rows, Totals = totals,
            Types = leaveTypes.Values.Where(t => t.IsActive).OrderBy(t => t.Code == Codes.Attendance.Leave).ThenBy(t => t.Code).ToList(),
            People = names.OrderBy(n => n.EmpNo).Select(n => (n.EmpNo, n.Name)).ToList()
        };
    }
}
