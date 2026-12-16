using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Controllers;

public class OvertimeInput
{
    /// <summary>所屬出勤日（月合計、國定假日、每日上限都以它為準）。</summary>
    [Display(Name = "日期"), Required(ErrorMessage = "請選日期")]
    public DateOnly? Date { get; set; }

    [Display(Name = "人員")]
    public List<string> EmpNos { get; set; } = [];

    /// <summary>實際開始、結束的日期（開始日期在所屬日前一天～後一天，最長 24 小時）。</summary>
    [Display(Name = "開始日期"), Required(ErrorMessage = "請選開始日期")]
    public DateOnly? StartDate { get; set; }

    [Display(Name = "開始"), Required(ErrorMessage = "請填開始時間")]
    public TimeOnly? Start { get; set; }

    [Display(Name = "結束日期"), Required(ErrorMessage = "請選結束日期")]
    public DateOnly? EndDate { get; set; }

    [Display(Name = "結束"), Required(ErrorMessage = "請填結束時間")]
    public TimeOnly? End { get; set; }

    /// <summary>區間裡的休息分鐘（15 的倍數）；時數＝區間－休息。空白視為 0。</summary>
    [Display(Name = "休息分鐘")]
    public int? BreakMinutes { get; set; }

    [Display(Name = "加班原因"), StringLength(200)]
    public string? Note { get; set; }
}

/// <summary>_QuarterTime 部分檢視的參數。</summary>
/// <summary>時間選擇（_QuarterTime）：欄位名稱、id、目前的值、分鐘的單位（加班請假 15 分鐘，工作分配 5 分鐘）。</summary>
public record QuarterTimeModel(string Name, string Id, TimeOnly? Value, int Step = 15);

public record OvertimeRow(Overtime Ot, string Name, DayLook Day, decimal Hours);
public record OvertimeTotalRow(string EmpNo, string Name, MonthOvertime Total);

public class OvertimePageModel
{
    public DateOnly First { get; init; }
    /// <summary>「新增加班」預設的日期：看本月時是今天，看其他月份時是那個月 1 號。</summary>
    public DateOnly NewDate { get; init; }
    public string? Emp { get; init; }
    public OvertimeInput Input { get; init; } = new();
    public List<OvertimeRow> Rows { get; init; } = [];
    public List<OvertimeTotalRow> Totals { get; init; } = [];
    /// <summary>篩選用：當月有出勤資料的人。</summary>
    public List<(string EmpNo, string Name)> People { get; init; } = [];
}

/// <summary>登記加班：選日期（所屬出勤日）、人員、開始日期＋時間、結束日期＋時間（可以跨夜）。</summary>
[Authorize(Policy = Roles.EditorPolicy)]
public class OvertimeController(AppDbContext db, ScheduleGenerator generator, TimeProvider clock) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>清單不用登入（只看不改）；新增、修改、刪除才要登入。</summary>
    [AllowAnonymous]
    public async Task<IActionResult> Index(int? year, int? month, string? emp)
    {
        var first = new DateOnly(year ?? Today.Year, month ?? Today.Month, 1);
        var date = first.Year == Today.Year && first.Month == Today.Month ? Today : first;
        return View(await BuildPage(first, emp, new OvertimeInput { Date = date }));
    }

    /// <summary>新增加班的表單頁；date 是預設日期（從列表頁帶過來）。</summary>
    public async Task<IActionResult> Create(DateOnly? date, string? emp, TimeOnly? start, TimeOnly? end,
        [FromQuery(Name = "break")] int? breakMinutes)
    {
        var d = date ?? Today;
        var input = new OvertimeInput { Date = d, StartDate = d, EndDate = d };
        // 月班表休假格點兩下帶來的預填：人、日期、正常班時段、休息
        if (!string.IsNullOrEmpty(emp) && await db.Employees.AnyAsync(e => e.EmpNo == emp))
            input.EmpNos = [emp];
        if (start is { } s && end is { } e && s != e)
        {
            input.Start = s;
            input.End = e;
            // 結束時間不晚於開始（例如夜班 19:30–07:30）：結束在隔天
            input.EndDate = e <= s ? d.AddDays(1) : d;
            input.BreakMinutes = breakMinutes ?? 0;
            // 預填的時段和他已登記的加班重疊：直接顯示友善訊息
            if (input.EmpNos.Count == 1
                && await OverlapChecker.FindOvertime(db, emp!, d, s, input.EndDate.Value, e) is { } hit)
            {
                var name = await db.Employees.Where(x => x.EmpNo == emp).Select(x => x.Name).FirstAsync();
                ModelState.AddModelError("Input.Start", OverlapChecker.Message(L, name, d, hit));
            }
        }
        return View(await BuildPage(new DateOnly(d.Year, d.Month, 1), null, input));
    }

    /// <summary>
    /// 表單用（JSON）：所有在職人員，以及他們在這天的狀態與當月加班時數。
    /// 表單先選人再選日期，所以這天沒有班表的人也列出（hasSchedule = false）。
    /// </summary>
    public async Task<IActionResult> DayInfo(DateOnly? date)
    {
        var day = date ?? Today;
        var first = new DateOnly(day.Year, day.Month, 1);
        var (shifts, types) = await LoadLooks();
        var employees = await db.Employees.Where(e => e.IsActive).OrderBy(e => e.EmpNo).ToListAsync();
        var attendances = await db.Attendances
            .Where(a => a.WorkDate == day && a.Employee!.IsActive)
            .Include(a => a.Overtimes).Include(a => a.Leaves)
            .ToDictionaryAsync(a => a.EmpNo);
        var isHoliday = (await db.HolidayDatesAsync(day, day)).Contains(day);
        var totals = await MonthTotals(first, shifts);
        // 休息日沒有班別：預設休息用他前後最近的班別（和新增頁預填一致）
        var near = (await db.Attendances
                .Where(a => a.ShiftCode != null && a.WorkDate >= day.AddDays(-60) && a.WorkDate <= day.AddDays(60))
                .Select(a => new { a.EmpNo, a.WorkDate, a.ShiftCode }).ToListAsync())
            .ToLookup(a => a.EmpNo, a => (a.WorkDate, a.ShiftCode));
        string[][] BreaksOf(string empNo) =>
            ShiftGuess.Nearest(near[empNo], day) is { } code && shifts.TryGetValue(code, out var sh)
                ? ShiftBreaks(sh) : [];

        var people = employees.Select(e =>
        {
            var t = totals.GetValueOrDefault(e.EmpNo);
            var total = t?.Total ?? 0;
            var cap = t?.Cap ?? OvertimeCalculator.DefaultCap;
            var abnormalCap = t?.AbnormalCap ?? OvertimeCalculator.DefaultAbnormalCap;
            var finalCap = t?.FinalCap ?? OvertimeCalculator.DefaultFinalCap;
            if (!attendances.TryGetValue(e.EmpNo, out var a))
                return new
                {
                    empNo = e.EmpNo, name = e.Name, hasSchedule = false,
                    label = L["這天沒有班表"].Value, color = "", working = false,
                    total, cap, abnormalCap, finalCap, dayHours = 0m, dayCap = OvertimeCalculator.DefaultDailyCap, start = (string?)null, end = (string?)null,
                    holidayFree = isHoliday ? OvertimeCalculator.HolidayFreeHours : 0m,
                    breaks = BreaksOf(e.EmpNo)
                };

            var look = DayLook.Of(a, shifts, types, L);
            // 當天已有的工時（休息日只算已登記的加班）；送出前 JS 加上這次的時數和上限比較
            var (dayHours, dayCap) = OvertimeCalculator.DayHours(a, shifts, a.Overtimes, a.Leaves);
            return new
            {
                empNo = e.EmpNo, name = e.Name, hasSchedule = true,
                label = look.Name, color = look.Color,
                working = a.AttendanceCode is Codes.Attendance.Work or Codes.Attendance.Overtime,
                total, cap, abnormalCap, finalCap, dayHours, dayCap,
                // 當天班別的到班、離班時間：離班用來帶入加班開始時間，到班用來判斷選的時間是不是在隔天（跨夜班）
                start = a.AttendanceCode == Codes.Attendance.Work && a.ShiftCode is { } sc0 && shifts.TryGetValue(sc0, out var st0)
                    ? st0.AttendStart.ToString("HH:mm") : null,
                end = a.AttendanceCode == Codes.Attendance.Work && a.ShiftCode is { } sc && shifts.TryGetValue(sc, out var st)
                    ? st.AttendEnd.ToString("HH:mm") : null,
                // 國定假日：這天前 8 小時工作時數不計入月合計，這天還剩多少不計入（JS 用 max(0, 這次時數 - holidayFree) 算計入多少）
                holidayFree = isHoliday ? OvertimeCalculator.HolidayFree(OvertimeCalculator.HolidayDayHours(a, shifts, a.Overtimes)) : 0m,
                breaks = BreaksOf(e.EmpNo)
            };
        }).ToList();
        return Json(people);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Input")] OvertimeInput input)
    {
        if (input.EmpNos.Count == 0) ModelState.AddModelError("Input.EmpNos", L["請至少選一個人"].Value);
        CheckQuarter(input, "Input.");
        CheckRange(input, "Input.");
        CheckBreak(input, "Input.");

        var date = input.Date ?? Today;
        var first = new DateOnly(date.Year, date.Month, 1);
        if (!ModelState.IsValid) return View("Create", await BuildPage(first, null, input));

        var (startDate, start) = (input.StartDate!.Value, input.Start!.Value);
        var (endDate, end) = (input.EndDate!.Value, input.End!.Value);
        var attendances = await db.Attendances
            .Where(a => a.WorkDate == date && input.EmpNos.Contains(a.EmpNo))
            .Include(a => a.Employee).Include(a => a.Overtimes)
            .ToListAsync();

        foreach (var empNo in input.EmpNos)
        {
            var a = attendances.FirstOrDefault(x => x.EmpNo == empNo);
            if (a is null)
            {
                ModelState.AddModelError("", L["{0} 在 {1} 還沒有班表，請先產生班表。", empNo, DateText.ShortDate(date)].Value);
                continue;
            }
            if (await OverlapChecker.FindOvertime(db, empNo, startDate, start, endDate, end) is { } hit)
                ModelState.AddModelError("Input.Start", OverlapChecker.Message(L, a.Employee!.Name, startDate, hit));
        }
        if (!ModelState.IsValid) return View("Create", await BuildPage(first, null, input));

        var now = DateTime.UtcNow;
        foreach (var a in attendances)
        {
            db.Overtimes.Add(new Overtime
            {
                EmpNo = a.EmpNo, WorkDate = date, StartDate = startDate, StartTime = start, EndDate = endDate, EndTime = end, BreakMinutes = input.BreakMinutes ?? 0,
                Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim(),
                CreatedAt = now, UpdatedAt = now
            });
            // 休息日（輪休、國定假日）來加班：格子改成「加」，並標成手動，重新產生班表時不會被蓋掉
            if (a.AttendanceCode is Codes.Attendance.Off or Codes.Attendance.Holiday)
            {
                a.AttendanceCode = Codes.Attendance.Overtime;
                a.IsManual = true;
                a.UpdatedAt = now;
            }
        }
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (OverlapChecker.IsOverlapViolation(ex))
        {
            // 併發：檢查之後、存檔之前別人剛登記了重疊的時段
            db.ChangeTracker.Clear();
            ModelState.AddModelError("Input.Start", await ConcurrentMessage(input.EmpNos, startDate, start, endDate, end));
            return View("Create", await BuildPage(first, null, input));
        }

        TempData["Message"] = L["已登記 {0} {1} 加班，共 {2} 人。", DateText.ShortDate(startDate), TimeRange.AfterDate(startDate, start, endDate, end), attendances.Count].Value;
        await WarnOverCap(date, input.EmpNos);
        return RedirectToAction(nameof(Index), new { year = date.Year, month = date.Month });
    }

    public async Task<IActionResult> Edit(int id)
    {
        var ot = await db.Overtimes.Include(o => o.Attendance).ThenInclude(a => a!.Employee)
            .FirstOrDefaultAsync(o => o.Id == id);
        if (ot is null) return NotFound();
        ViewBag.Ot = ot;
        ViewBag.OtInfo = await EditInfo(ot);
        return View(new OvertimeInput
        {
            Date = ot.WorkDate, EmpNos = [ot.EmpNo], StartDate = ot.StartDate, Start = ot.StartTime, EndDate = ot.EndDate, End = ot.EndTime,
            BreakMinutes = ot.BreakMinutes, Note = ot.Note
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, OvertimeInput input)
    {
        var ot = await db.Overtimes.Include(o => o.Attendance).ThenInclude(a => a!.Employee)
            .FirstOrDefaultAsync(o => o.Id == id);
        if (ot is null) return NotFound();

        // 所屬日期不能改（要換天請刪掉重登）
        input.Date = ot.WorkDate;
        ModelState.Remove(nameof(OvertimeInput.Date));
        CheckQuarter(input, "");
        CheckRange(input, "");
        CheckBreak(input, "");
        if (ModelState.IsValid && input is { StartDate: { } sd0, Start: { } s0, EndDate: { } ed0, End: { } e0 })
        {
            if (await OverlapChecker.FindOvertime(db, ot.EmpNo, sd0, s0, ed0, e0, id) is { } hit)
                ModelState.AddModelError(nameof(input.Start), OverlapChecker.Message(L, ot.Attendance!.Employee!.Name, sd0, hit));
        }
        if (!ModelState.IsValid)
        {
            ViewBag.Ot = ot;
            ViewBag.OtInfo = await EditInfo(ot);
            return View(input);
        }

        ot.StartDate = input.StartDate!.Value;
        ot.StartTime = input.Start!.Value;
        ot.EndDate = input.EndDate!.Value;
        ot.EndTime = input.End!.Value;
        ot.BreakMinutes = input.BreakMinutes ?? 0;
        ot.Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        ot.UpdatedAt = DateTime.UtcNow;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (OverlapChecker.IsOverlapViolation(ex))
        {
            db.ChangeTracker.Clear();
            ot = (await db.Overtimes.Include(o => o.Attendance).ThenInclude(a => a!.Employee).FirstOrDefaultAsync(o => o.Id == id))!;
            ModelState.AddModelError(nameof(input.Start), await ConcurrentMessage([ot.EmpNo], input.StartDate!.Value, input.Start!.Value, input.EndDate!.Value, input.End!.Value, id));
            ViewBag.Ot = ot;
            ViewBag.OtInfo = await EditInfo(ot);
            return View(input);
        }

        TempData["Message"] = L["已修改 {0} {1} 的加班。", ot.Attendance!.Employee!.Name, DateText.ShortDate(ot.WorkDate)].Value;
        await WarnOverCap(ot.WorkDate, [ot.EmpNo]);
        return RedirectToAction(nameof(Index), new { year = ot.WorkDate.Year, month = ot.WorkDate.Month });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var ot = await db.Overtimes.Include(o => o.Attendance).ThenInclude(a => a!.Employee)
            .FirstOrDefaultAsync(o => o.Id == id);
        if (ot is null) return NotFound();
        var a = ot.Attendance!;
        db.Overtimes.Remove(ot);

        // 休息日加班的最後一筆刪掉了：還原成休息，交給班表規則重新判斷
        var others = await db.Overtimes.CountAsync(o => o.EmpNo == ot.EmpNo && o.WorkDate == ot.WorkDate && o.Id != id);
        var restore = others == 0 && a.AttendanceCode == Codes.Attendance.Overtime;
        if (restore)
        {
            a.AttendanceCode = Codes.Attendance.Off;
            a.IsManual = false;
            a.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
        if (restore) await generator.GenerateAsync(ot.WorkDate, ot.WorkDate, ot.EmpNo);

        TempData["Message"] = L["已刪除 {0} {1} {2} 的加班。", a.Employee!.Name, DateText.ShortDate(ot.StartDate), TimeRange.AfterDate(ot.StartDate, ot.StartTime, ot.EndDate, ot.EndTime)].Value;
        return RedirectToAction(nameof(Index), new { year = ot.WorkDate.Year, month = ot.WorkDate.Month });
    }

    /// <summary>班別的休息時段（HH:mm 字串，給表單 JS 算預設休息）。</summary>
    private static string[][] ShiftBreaks(ShiftType s)
    {
        var list = new List<string[]>();
        if (s.Break1Start is { } a && s.Break1End is { } b) list.Add([a.ToString("HH:mm"), b.ToString("HH:mm")]);
        if (s.Break2Start is { } c && s.Break2End is { } d) list.Add([c.ToString("HH:mm"), d.ToString("HH:mm")]);
        return list.ToArray();
    }

    /// <summary>休息分鐘：15 的倍數，0 ≤ 休息 &lt; 加班區間長度。</summary>
    private void CheckBreak(OvertimeInput input, string prefix)
    {
        var minutes = input.BreakMinutes ?? 0;
        var key = prefix + nameof(input.BreakMinutes);
        // 區間有問題（沒填、結束不晚於開始、超過 24 小時）時只檢查 15 的倍數，區間的錯誤由 CheckRange 說
        if (input is not { StartDate: { } sd, Start: { } s, EndDate: { } ed, End: { } e }
            || OvertimeCalculator.Minutes(sd, s, ed, e) is var len && (len <= 0 || len > TimeInputRules.MaxRangeMinutes))
        {
            if (minutes < 0 || minutes % 15 != 0) ModelState.AddModelError(key, L["休息分鐘要是 15 的倍數"].Value);
            return;
        }
        switch (OvertimeCalculator.CheckBreak(OvertimeCalculator.Minutes(sd, s, ed, e), minutes))
        {
            case OvertimeCalculator.BreakCheck.NotQuarter: ModelState.AddModelError(key, L["休息分鐘要是 15 的倍數"].Value); break;
            case OvertimeCalculator.BreakCheck.TooLong: ModelState.AddModelError(key, L["休息要比加班時間短"].Value); break;
        }
    }

    private IStringLocalizer<SharedResource> L => HttpContext.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();

    /// <summary>資料庫排除條件擋下來時的訊息：能找出撞到哪一筆就說清楚，找不到就用通用訊息。</summary>
    private async Task<string> ConcurrentMessage(IEnumerable<string> empNos, DateOnly startDate, TimeOnly start, DateOnly endDate, TimeOnly end, int? editingId = null)
    {
        foreach (var empNo in empNos)
            if (await OverlapChecker.FindOvertime(db, empNo, startDate, start, endDate, end, editingId) is { } hit)
            {
                var name = await db.Employees.Where(e => e.EmpNo == empNo).Select(e => e.Name).FirstOrDefaultAsync() ?? empNo;
                return OverlapChecker.Message(L, name, startDate, hit);
            }
        return L["時段和已登記的加班重疊，請重新整理後再試"].Value;
    }

    /// <summary>加班以 15 分鐘為單位（分鐘只能是 00、15、30、45）；開始不能等於結束。錯誤顯示在時間欄位下面。</summary>
    private void CheckQuarter(OvertimeInput input, string prefix)
    {
        foreach (var p in TimeInputRules.Check(input.Start, input.End, 15, allowSame: true))
            switch (p)
            {
                case TimeInputRules.Problem.StartNotOnStep: ModelState.AddModelError(prefix + nameof(input.Start), L["開始時間的分鐘只能選 00、15、30、45"].Value); break;
                case TimeInputRules.Problem.EndNotOnStep: ModelState.AddModelError(prefix + nameof(input.End), L["結束時間的分鐘只能選 00、15、30、45"].Value); break;
            }
    }

    /// <summary>開始日期要在所屬日前一天～後一天；結束日期時間要晚於開始日期時間，最長 24 小時。錯誤顯示在欄位下面。</summary>
    private void CheckRange(OvertimeInput input, string prefix)
    {
        if (input is not { Date: { } day, StartDate: { } sd, Start: { } s, EndDate: { } ed, End: { } e }) return;
        foreach (var p in TimeInputRules.CheckRange(day, sd, s, ed, e))
            switch (p)
            {
                case TimeInputRules.RangeProblem.StartDateOutOfRange: ModelState.AddModelError(prefix + nameof(input.StartDate), L["開始日期要在所屬日期的前一天到後一天之間"].Value); break;
                case TimeInputRules.RangeProblem.EndNotAfterStart: ModelState.AddModelError(prefix + nameof(input.End), L["結束要晚於開始"].Value); break;
                case TimeInputRules.RangeProblem.TooLong: ModelState.AddModelError(prefix + nameof(input.End), L["最長 24 小時"].Value); break;
            }
    }

    /// <summary>存檔後檢查：當天工時超過每日上限、當月加班超過每月上限，都只提醒不擋。</summary>
    private async Task WarnOverCap(DateOnly date, IEnumerable<string> empNos)
    {
        var emps = empNos.ToList();
        var first = new DateOnly(date.Year, date.Month, 1);
        var (shifts, _) = await LoadLooks();
        var names = await db.Employees.Where(e => emps.Contains(e.EmpNo)).ToDictionaryAsync(e => e.EmpNo, e => e.Name);
        string Name(string empNo) => names.GetValueOrDefault(empNo, empNo);
        var F = OvertimeCalculator.Format;
        var messages = new List<string>();

        var day = await db.Attendances.Where(a => a.WorkDate == date && emps.Contains(a.EmpNo))
            .Include(a => a.Overtimes).Include(a => a.Leaves).ToListAsync();
        var dayOver = day.Select(a => (a.EmpNo, H: OvertimeCalculator.DayHours(a, shifts, a.Overtimes, a.Leaves)))
            .Where(x => x.H.Hours > x.H.Cap).ToList();
        if (dayOver.Count > 0)
            messages.Add(L["{0} 超過每日工時上限：{1}", DateText.ShortDate(date), string.Join(L["、"].Value, dayOver.Select(x =>
                L["{0} {1} / {2} 小時", Name(x.EmpNo), F(x.H.Hours), F(x.H.Cap)].Value))].Value);

        var totals = await MonthTotals(first, shifts);
        // 依嚴重程度分行：超過最終在最上面，其次超過異常、超過上限
        var monthRows = emps.Select(e => totals.GetValueOrDefault(e)).Where(t => t is { IsOver: true }).Select(t => t!).ToList();
        foreach (var lv in new[] { OtLevel.OverFinal, OtLevel.OverAbnormal, OtLevel.OverCap })
        {
            var hit = monthRows.Where(t => t.Level == lv).ToList();
            if (hit.Count > 0)
                messages.Add(L["{0}：{1}", L.Text(lv), string.Join(L["、"].Value, hit.Select(t =>
                    L["{0} {1} / {2} 小時", Name(t.EmpNo), F(t.Total), F(OtLevelUi.Limit(lv, t.Cap, t.AbnormalCap, t.FinalCap))].Value))].Value);
        }

        if (messages.Count > 0) TempData["Warning"] = string.Join("\n", messages);
    }

    /// <summary>編輯表單用：這個人當月的累計（含這筆）、三個上限、這筆原本的時數、國定假日這天還剩多少不計入（holidayFree，不含這筆）；JS 扣掉原本計入的再加新計入的算「登記後」。</summary>
    private async Task<object> EditInfo(Overtime ot)
    {
        var first = new DateOnly(ot.WorkDate.Year, ot.WorkDate.Month, 1);
        var (shifts, _) = await LoadLooks();
        var t = (await MonthTotals(first, shifts)).GetValueOrDefault(ot.EmpNo);
        // 國定假日：這天前 8 小時工作時數不計入月合計；算「這天其他工作時數」之後還剩多少不計入（不含這筆）
        var holidayFree = 0m;
        if ((await db.HolidayDatesAsync(ot.WorkDate, ot.WorkDate)).Contains(ot.WorkDate))
        {
            var others = await db.Overtimes.Where(o => o.EmpNo == ot.EmpNo && o.WorkDate == ot.WorkDate && o.Id != ot.Id).ToListAsync();
            holidayFree = ot.Attendance is { } att
                ? OvertimeCalculator.HolidayFree(OvertimeCalculator.HolidayDayHours(att, shifts, others))
                : OvertimeCalculator.HolidayFreeHours;
        }
        return new
        {
            total = t?.Total ?? 0,
            cap = t?.Cap ?? OvertimeCalculator.DefaultCap,
            abnormalCap = t?.AbnormalCap ?? OvertimeCalculator.DefaultAbnormalCap,
            finalCap = t?.FinalCap ?? OvertimeCalculator.DefaultFinalCap,
            orig = OvertimeCalculator.Hours(ot),
            holidayFree,
            name = ot.Attendance?.Employee?.Name ?? ot.EmpNo,
            // 他那天班別的到班、離班：表單用來判斷選的時間是不是隔天（跨夜班）
            shiftStart = ot.Attendance?.ShiftCode is { } sc && shifts.TryGetValue(sc, out var sh) ? sh.AttendStart.ToString("HH:mm") : null,
            shiftEnd = ot.Attendance?.ShiftCode is { } sc2 && shifts.TryGetValue(sc2, out var sh2) ? sh2.AttendEnd.ToString("HH:mm") : null,
        };
    }

    private async Task<(Dictionary<string, ShiftType>, Dictionary<string, AttendanceType>)> LoadLooks() =>
        (await db.ShiftTypes.ToDictionaryAsync(s => s.Code), await db.AttendanceTypes.ToDictionaryAsync(t => t.Code));

    private async Task<Dictionary<string, MonthOvertime>> MonthTotals(DateOnly first, Dictionary<string, ShiftType> shifts)
    {
        var last = first.AddMonths(1).AddDays(-1);
        var attendances = await db.Attendances.Where(a => a.WorkDate >= first && a.WorkDate <= last).ToListAsync();
        var overtimes = await db.Overtimes.Where(o => o.WorkDate >= first && o.WorkDate <= last).ToListAsync();
        return OvertimeCalculator.MonthTotals(attendances, overtimes, shifts, await db.HolidayDatesAsync(first, last));
    }

    private async Task<OvertimePageModel> BuildPage(DateOnly first, string? emp, OvertimeInput input)
    {
        var last = first.AddMonths(1).AddDays(-1);
        var (shifts, types) = await LoadLooks();

        var attendances = await db.Attendances
            .Where(a => a.WorkDate >= first && a.WorkDate <= last)
            .Include(a => a.Employee)
            .ToListAsync();
        var byKey = attendances.ToDictionary(a => (a.EmpNo, a.WorkDate));
        var names = attendances.GroupBy(a => a.EmpNo).ToDictionary(g => g.Key, g => g.First().Employee!.Name);

        var query = db.Overtimes.Where(o => o.WorkDate >= first && o.WorkDate <= last);
        var all = await query.ToListAsync();
        var rows = all
            .Where(o => string.IsNullOrEmpty(emp) || o.EmpNo == emp)
            .OrderByDescending(o => o.WorkDate).ThenBy(o => o.EmpNo).ThenBy(o => o.StartDate).ThenBy(o => o.StartTime)
            .Select(o => new OvertimeRow(o, names.GetValueOrDefault(o.EmpNo, o.EmpNo),
                byKey.TryGetValue((o.EmpNo, o.WorkDate), out var a)
                    ? DayLook.Of(a, shifts, types, L)
                    : new DayLook("?", L["沒有班表"].Value, "#FFFFFF"),
                OvertimeCalculator.Hours(o)))
            .ToList();

        var totals = OvertimeCalculator.MonthTotals(attendances, all, shifts, await db.HolidayDatesAsync(first, last)).Values
            .Where(t => t.Total > 0 && (string.IsNullOrEmpty(emp) || t.EmpNo == emp))
            .OrderByDescending(t => t.Total)
            .Select(t => new OvertimeTotalRow(t.EmpNo, names.GetValueOrDefault(t.EmpNo, t.EmpNo), t))
            .ToList();

        return new OvertimePageModel
        {
            First = first, NewDate = first.Year == Today.Year && first.Month == Today.Month ? Today : first,
            Emp = emp, Input = input, Rows = rows, Totals = totals,
            People = names.OrderBy(n => n.Key).Select(n => (n.Key, n.Value)).ToList()
        };
    }
}
