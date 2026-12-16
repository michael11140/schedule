using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Controllers;

public class TaskInput
{
    [Display(Name = "日期"), Required(ErrorMessage = "請選日期")]
    public DateOnly? Date { get; set; }

    /// <summary>勾選 = 整個班（開始、結束存空白）。</summary>
    [Display(Name = "整個班")]
    public bool WholeShift { get; set; }

    /// <summary>實際開始、結束的日期（可以和 Date 差一天，例如夜班的凌晨）；整個班時不用。</summary>
    [Display(Name = "開始日期")]
    public DateOnly? StartDate { get; set; }

    [Display(Name = "開始時間")]
    public TimeOnly? Start { get; set; }

    [Display(Name = "結束日期")]
    public DateOnly? EndDate { get; set; }

    [Display(Name = "結束時間")]
    public TimeOnly? End { get; set; }

    [Display(Name = "產線")]
    public string? LineCode { get; set; }

    [Display(Name = "機台")]
    public string? EquipmentCode { get; set; }

    [Display(Name = "工作項目")]
    public string? ItemCode { get; set; }

    [Display(Name = "說明"), StringLength(200)]
    public string? Description { get; set; }

    [Display(Name = "人員")]
    public List<string> EmpNos { get; set; } = [];

    /// <summary>工作時間超出派的人的班時，超出的部分順便幫他報加班（超過每日、每月上限就擋下）。</summary>
    [Display(Name = "超出班的部分幫他報加班")]
    public bool Overtime { get; set; }
}

/// <summary>
/// 分配表上的一塊工作。Top、Height 是佔整條時間（由上到下）的百分比；
/// 同一個人時間重疊的工作並排在他那一直行裡，Lane 是第幾個、Lanes 是一共幾個。
/// </summary>
public record TaskBar(int Id, double Top, double Height, int Lane, bool Clash, bool OutOfShift, string Color, string Time, bool Whole, string Label, string? Note, string Title);
/// <summary>分配表上的底色區塊（休息時間、請假）。</summary>
public record TimeMark(double Top, double Height, string Color, string Title);
/// <summary>一個人一直行。</summary>
public record TaskPersonColumn(string EmpNo, string Name, string Crew, List<TaskBar> Bars, int Lanes, List<TimeMark> Leaves, List<TimeMark> Overtimes, List<TimeSpanOnShift> Allowed, OvertimeRoom Room);
/// <summary>
/// 同一個班別時段一張表：上班的人（不分班組）並排，每人一直行、每小時一橫列。
/// 有人加班時表會往前、往後延長；Off 是延長出來、不在班內的時段（灰底），加班的人在自己那直行用 Overtimes 標出來。
/// </summary>
public record TaskShiftGroup(string Title, string Time, int Start, int GrowMin, int GrowMax, List<TimeOnly> Hours, List<TimeMark> Breaks, List<TimeMark> Off, List<TaskPersonColumn> People)
{
    public int Unassigned => People.Count(r => r.Bars.Count == 0);
}

/// <summary>某人這天還能再加班幾分鐘：Day 依每日工時上限、Month 依每月加班上限（負的＝已經超過）；另帶當月累計與三個上限，用來判斷會超過哪一段。</summary>
/// <remarks>國定假日那天，前 8 小時工作時數不計入月合計：HolidayFreeMin 是這天還剩幾分鐘不計入（非國定假日為 0），Month 已把它算進去。</remarks>
public record OvertimeRoom(int Day, int Month, decimal MonthTotal = 0,
    decimal Cap = OvertimeCalculator.DefaultCap, decimal AbnormalCap = OvertimeCalculator.DefaultAbnormalCap, decimal FinalCap = OvertimeCalculator.DefaultFinalCap,
    int HolidayFreeMin = 0);

/// <summary>畫分配表（_TaskBoard）用：分組、日期、能不能點格子新增和點工作修改。</summary>
public record TaskBoardModel(DateOnly Date, List<TaskShiftGroup> Groups, bool Editable);

/// <summary>派工表單的一個人；ShiftStart、ShiftEnd 是他那天班別的到班、離班（HH:mm），表單用來判斷選的時間是不是在隔天。</summary>
public record TaskPerson(string EmpNo, string Name, bool Working, string Info, string? ShiftStart = null, string? ShiftEnd = null);
public record TaskPeopleGroup(string Title, List<TaskPerson> People);

public class TaskFormModel
{
    public int? Id { get; init; }
    /// <summary>從哪一筆複製來的（新增頁換日期時保留）。</summary>
    public int? CopyFrom { get; set; }
    public TaskInput Input { get; init; } = new();
    public List<TaskPeopleGroup> People { get; init; } = [];
    public List<Line> Lines { get; init; } = [];
    /// <summary>給畫面上的 JavaScript：機台（依產線篩選）與工作項目（依機台類型篩選）。</summary>
    public object Equipments { get; init; } = Array.Empty<object>();
    public object Items { get; init; } = Array.Empty<object>();
}

/// <summary>
/// 工作分配的新增、修改、拖曳、複製、刪除和每日備註（都要登入）。分配表本身顯示在「工作分配」首頁（TodayController），
/// 當天上班的人每人一直行、每小時一橫列，工作畫成色塊。一筆工作可以派給好幾個人。
/// 同一個人時間重疊只提醒、照樣存。存檔後都回到首頁那一天。
/// </summary>
[Authorize(Policy = Roles.EditorPolicy)]
public class TasksController(AppDbContext db, TimeProvider clock) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>工作分配頁已經合併到首頁（TodayController）：舊網址 /Tasks?date= 轉過去（沒登入也可以，首頁不用登入）。</summary>
    [AllowAnonymous]
    public IActionResult Index(DateOnly? date) =>
        RedirectToAction("Index", "Today", date is { } d ? new { date = d.ToString("yyyy-MM-dd") } : null);

    /// <summary>存檔後回到首頁那一天。</summary>
    private RedirectToActionResult BackToDay(DateOnly day) =>
        RedirectToAction("Index", "Today", new { date = day.ToString("yyyy-MM-dd") });

    /// <summary>
    /// 新增：從分配表點進來會帶 emp（人）和 startMin（點的那一列的開始，預設一小時）；
    /// 在表上拖曳一段時，另外帶 endMin（拖到哪裡）。startMin、endMin 是分配表時間軸上的分鐘（從 date 那天 0 點算，超過 1440 就是隔天），
    /// 伺服器換成開始、結束的日期和時間。
    /// </summary>
    public async Task<IActionResult> Create(DateOnly? date, string? emp, int? startMin, int? endMin, int? copy, bool overtime = false)
    {
        // overtime：在分配表上拖到班外、選了「報加班」時帶進來，表單上的「幫他報加班」預設勾起來
        var day = date ?? Today;
        var input = new TaskInput { Date = day, WholeShift = startMin is null, Overtime = overtime, StartDate = day, EndDate = day };
        if (startMin is { } s)
        {
            var e = endMin is { } e0 && e0 > s ? e0 : s + 60;
            (input.StartDate, input.Start) = TaskTimeline.FromMinute(day, s);
            (input.EndDate, input.End) = TaskTimeline.FromMinute(day, e);
        }
        // 從修改頁按「複製成新工作」：帶入原本那筆的時間和內容（日期可以改，人要重新選）
        if (copy is { } cid && await db.Tasks.FindAsync(cid) is { } src)
        {
            input.Date = date ?? src.WorkDate;
            input.WholeShift = src.StartTime is null;
            // 開始、結束日期跟著所屬日期一起平移（複製到別天時，隔天凌晨還是隔天）
            var days = input.Date.Value.DayNumber - src.WorkDate.DayNumber;
            input.StartDate = src.StartDate?.AddDays(days) ?? input.Date;
            input.EndDate = src.EndDate?.AddDays(days) ?? input.Date;
            input.Start = src.StartTime;
            input.End = src.EndTime;
            input.LineCode = src.LineCode;
            input.EquipmentCode = src.EquipmentCode;
            input.ItemCode = src.ItemCode;
            input.Description = src.Description;
        }
        if (!string.IsNullOrEmpty(emp)) input.EmpNos.Add(emp);
        var form = await BuildForm(null, input, []);
        form.CopyFrom = copy;
        return View("Form", form);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Input")] TaskInput input)
    {
        await Validate(input, []);
        var plans = ModelState.IsValid ? await PlanOvertimes(input) : [];
        AddConflicts(plans);
        if (!ModelState.IsValid) return View("Form", await BuildForm(null, input, []));

        var now = DateTime.UtcNow;
        var task = new WorkTask { CreatedAt = now };
        Apply(task, input, now);
        db.Tasks.Add(task);
        var (ot, overlap) = await SaveTogether(() => ApplyOvertimes(plans));
        if (overlap)
        {
            ModelState.AddModelError("Input.Start", OverlapFallback);
            return View("Form", await BuildForm(null, input, []));
        }
        await Report(task.WorkDate, task.Id, L["已新增"].Value, ot, CapWarnings(plans));
        return BackToDay(task.WorkDate);
    }

    public async Task<IActionResult> Edit(int id)
    {
        var t = await db.Tasks.Include(x => x.Assignees).FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        var input = new TaskInput
        {
            Date = t.WorkDate, WholeShift = t.StartTime is null, StartDate = t.StartDate ?? t.WorkDate, Start = t.StartTime,
            EndDate = t.EndDate ?? t.WorkDate, End = t.EndTime,
            LineCode = t.LineCode, EquipmentCode = t.EquipmentCode, ItemCode = t.ItemCode, Description = t.Description,
            EmpNos = t.Assignees.Select(a => a.EmpNo).ToList()
        };
        return View("Form", await BuildForm(id, input, input.EmpNos));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind(Prefix = "Input")] TaskInput input)
    {
        var t = await db.Tasks.Include(x => x.Assignees).FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        // 日期不能改（要換天請刪掉重排）；原本派的人就算這天後來沒上班，也可以留著（不然改不動這筆）
        input.Date = t.WorkDate;
        ModelState.Remove("Input.Date");
        var kept = t.Assignees.Select(a => a.EmpNo).ToList();
        await Validate(input, kept, t.ItemCode);
        var plans = ModelState.IsValid ? await PlanOvertimes(input) : [];
        AddConflicts(plans);
        if (!ModelState.IsValid) return View("Form", await BuildForm(id, input, kept));

        Apply(t, input, DateTime.UtcNow);
        var (ot, overlap) = await SaveTogether(() => ApplyOvertimes(plans));
        if (overlap)
        {
            ModelState.AddModelError("Input.Start", OverlapFallback);
            return View("Form", await BuildForm(id, input, kept));
        }
        await Report(t.WorkDate, t.Id, L["已儲存"].Value, ot, CapWarnings(plans));
        return BackToDay(t.WorkDate);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var t = await db.Tasks.Include(x => x.Item).FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        db.Tasks.Remove(t);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除 {0} {1} 的{2}。", DateText.ShortDate(t.WorkDate), TaskTimeline.TimeText(t, L), LocalizedName.Of(t.Item, L["工作"].Value)].Value;
        return BackToDay(t.WorkDate);
    }


    /// <summary>
    /// 在分配表上拖曳工作色塊的上緣或下緣，直接改開始、結束（5 分鐘為單位）。startMin、endMin 是分配表時間軸上的分鐘（從所屬日 0 點算），伺服器換成日期＋時間。
    /// 一筆工作派給好幾個人時，所有人的這筆一起改。成功後畫面重新載入，重疊、超出班的提醒照樣顯示。
    /// overtime = true 時，超出 emp 的班的部分幫他報加班（超過每日工時、每月加班上限只提醒，照樣存）。
    /// 工作和加班在同一個交易裡存，不會只存一半。
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Resize(int id, int startMin, int endMin, string? emp = null, bool overtime = false)
    {
        var t = await db.Tasks.FindAsync(id);
        if (t is null) return NotFound();
        if (RangeError(t.WorkDate, startMin, endMin) is { } bad) return BadRequest(bad);
        var plan = overtime && emp is not null ? await PlanOvertime(t.WorkDate, new TimeSpanOnShift(startMin, endMin), emp) : null;
        if (plan?.Conflict is { } conflict) return BadRequest(conflict);
        SetSpan(t, startMin, endMin);
        t.UpdatedAt = DateTime.UtcNow;
        var (ot, overlap) = await SaveTogether(() => ApplyOvertime(plan));
        if (overlap) return BadRequest(OverlapFallback);
        await Report(t.WorkDate, t.Id, L["已調整"].Value, ot, plan?.Warning);
        return Ok();
    }

    /// <summary>要報的加班：哪個人、超出的時段（班的時間軸上的分鐘）；Warning 有值表示會超過上限（只提醒，照樣報）。</summary>
    private record OvertimePlan(Attendance Attendance, ShiftType Shift, List<TimeSpanOnShift> Gaps, string? Warning, string? Conflict = null, OtLevel Level = OtLevel.Within);

    private IStringLocalizer<SharedResource> L => HttpContext.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();

    private string OverlapFallback => L["時段和已登記的加班重疊，請重新整理後再試"].Value;

    /// <summary>工作和加班放在同一個交易存；資料庫排除條件擋下重疊的加班時（Postgres 23P01）回傳 overlap = true，什麼都沒存。</summary>
    private async Task<(string? Ot, bool Overlap)> SaveTogether(Func<Task<string?>> applyOvertime)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            await db.SaveChangesAsync();
            var ot = await applyOvertime();
            await tx.CommitAsync();
            return (ot, false);
        }
        catch (DbUpdateException ex) when (OverlapChecker.IsOverlapViolation(ex))
        {
            db.ChangeTracker.Clear();
            return (null, true);
        }
    }

    /// <summary>自動報的加班撞到已登記的加班時，把友善訊息放到表單的時間欄位。</summary>
    private void AddConflicts(IEnumerable<OvertimePlan> plans)
    {
        foreach (var p in plans)
            if (p.Conflict is { } c) ModelState.AddModelError("Input.Start", c);
    }

    /// <summary>
    /// 工作放在 emp 的 start～end 時，超出他的班和既有加班的部分（15 分鐘為單位往外取整）要報多少加班，
    /// 並檢查報了之後會不會超過每日工時上限、每月加班上限（只提醒）。沒有要報的回傳 null。不存檔。
    /// </summary>
    private async Task<OvertimePlan?> PlanOvertime(DateOnly day, TimeSpanOnShift? want, string emp)
    {
        if (want is not { } span) return null;
        var a = await db.Attendances.Include(x => x.Overtimes).Include(x => x.Leaves).Include(x => x.Employee)
            .FirstOrDefaultAsync(x => x.WorkDate == day && x.EmpNo == emp);
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        if (a?.ShiftCode is not { } sc || !shifts.TryGetValue(sc, out var shift)) return null;

        List<TimeSpanOnShift> allowed = [TaskTimeline.Span(shift, null, null), .. a.Overtimes.Select(TaskTimeline.Span)];
        var gaps = TaskTimeline.Uncovered(span, allowed);
        if (gaps.Count == 0) return null;

        var need = gaps.Sum(g => g.End - g.Start);
        var room = (await OvertimeRooms(db, day, [a], shifts))[emp];
        var name = a.Employee?.Name ?? emp;
        string H(int minutes) => OvertimeCalculator.Format(Math.Max(0, minutes) / 60m);
        // 報了之後這個月的累計會到哪一段：只提醒不擋
        // 國定假日那天先用掉不計入的額度，超過的才計入
        var counted = Math.Max(0, need - room.HolidayFreeMin);
        var monthLevel = OvertimeCalculator.Level(room.MonthTotal + counted / 60m, room.Cap, room.AbnormalCap, room.FinalCap);
        string? warning = need > room.Day
            ? L["{0} 加班 {1} 小時，超過每日工時上限（這天原本還能加 {2} 小時）", name, H(need), H(room.Day)].Value
            : monthLevel switch
            {
                OtLevel.OverFinal => L["{0} 加班 {1} 小時，會超過最終上限（這個月原本離最終上限還有 {2} 小時）", name, H(need), H((int)Math.Floor((room.FinalCap - room.MonthTotal) * 60))].Value,
                OtLevel.OverAbnormal => L["{0} 加班 {1} 小時，會超過異常上限（這個月原本離異常上限還有 {2} 小時）", name, H(need), H((int)Math.Floor((room.AbnormalCap - room.MonthTotal) * 60))].Value,
                OtLevel.OverCap => L["{0} 加班 {1} 小時，超過每月加班上限（這個月原本還能加 {2} 小時）", name, H(need), H(room.Month)].Value,
                _ => null,
            };
        // 要報的時段不能和這個人已登記的加班重疊（包含前一天跨夜到今天、今天跨夜到隔天的）
        string? conflict = null;
        foreach (var g in gaps)
        {
            var (sd, st) = TaskTimeline.FromMinute(day, g.Start);
            var (ed, et) = TaskTimeline.FromMinute(day, g.End);
            if (await OverlapChecker.FindOvertime(db, emp, sd, st, ed, et) is { } hit)
            {
                conflict = OverlapChecker.Message(L, name, sd, hit);
                break;
            }
        }
        return new OvertimePlan(a, shift, gaps, warning, conflict, need > room.Day ? OtLevel.Within : monthLevel);
    }

    /// <summary>表單勾了「幫他報加班」：每個派的人各自算要報的加班；超過上限只提醒（見 CapWarnings）。</summary>
    private async Task<List<OvertimePlan>> PlanOvertimes(TaskInput input)
    {
        var plans = new List<OvertimePlan>();
        if (!input.Overtime || input.WholeShift || input.Date is not { } day || InputSpan(input) is not { } span) return plans;
        foreach (var emp in input.EmpNos)
            if (await PlanOvertime(day, span, emp) is { } p)
                plans.Add(p);
        return plans;
    }

    private static string? CapWarnings(List<OvertimePlan> plans) =>
        plans.Any(p => p.Warning is not null) ? string.Join("；", plans.Where(p => p.Warning is not null).OrderByDescending(p => p.Level).Select(p => p.Warning!)) : null;

    private async Task<string?> ApplyOvertimes(List<OvertimePlan> plans)
    {
        var done = new List<string>();
        foreach (var p in plans)
            if (await ApplyOvertime(p) is { } msg) done.Add(msg);
        return done.Count > 0 ? string.Join("、", done) : null;
    }

    /// <summary>
    /// 照 PlanOvertime 的結果登記加班：和既有的加班相接時直接延長那一筆，不然新增一筆。
    /// 回傳訊息（例如「小明 加班 19:30–20:30」），沒有要報的回傳 null。
    /// </summary>
    private async Task<string?> ApplyOvertime(OvertimePlan? plan)
    {
        if (plan is null) return null;
        var (a, shift) = (plan.Attendance, plan.Shift);
        var spans = a.Overtimes.Select(o => (Ot: o, Span: TaskTimeline.Span(o))).ToList();
        var now = DateTime.UtcNow;
        foreach (var g in plan.Gaps)
        {
            var (sd, st) = TaskTimeline.FromMinute(a.WorkDate, g.Start);
            var (ed, et) = TaskTimeline.FromMinute(a.WorkDate, g.End);
            // 和既有的加班相接（例如原本 19:30–20:30，現在要到 21:00）就延長那一筆，不另外多一筆
            if (spans.FirstOrDefault(x => x.Span.End == g.Start) is { Ot: not null } before)
            {
                (before.Ot.EndDate, before.Ot.EndTime) = (ed, et);
                before.Ot.UpdatedAt = now;
            }
            else if (spans.FirstOrDefault(x => x.Span.Start == g.End) is { Ot: not null } after)
            {
                (after.Ot.StartDate, after.Ot.StartTime) = (sd, st);
                after.Ot.UpdatedAt = now;
            }
            else
            {
                db.Overtimes.Add(new Overtime
                {
                    EmpNo = a.EmpNo, WorkDate = a.WorkDate, StartDate = sd, StartTime = st, EndDate = ed, EndTime = et,
                    Note = "工作分配時登記", CreatedAt = now, UpdatedAt = now // i18n-skip：寫進資料庫的備註
                });
            }
        }
        await db.SaveChangesAsync();
        return L["{0} 加班 {1}", a.Employee?.Name ?? a.EmpNo, string.Join(L["、"].Value, plan.Gaps.Select(g =>
        {
            var (sd, st) = TaskTimeline.FromMinute(a.WorkDate, g.Start);
            var (ed, et) = TaskTimeline.FromMinute(a.WorkDate, g.End);
            return TimeRange.Text(sd, st, ed, et);
        }))].Value;
    }

    /// <summary>表單的開始、結束日期＋時間換成時間軸上的分鐘（從所屬日 0 點算）；有一個沒填回傳 null。</summary>
    private static TimeSpanOnShift? InputSpan(TaskInput input) =>
        input.Date is { } day && input.StartDate is { } sd && input.Start is { } st && input.EndDate is { } ed && input.End is { } et
            ? TaskTimeline.Span(day, sd, st, ed, et) : null;

    /// <summary>
    /// 拖曳送來的開始、結束（時間軸分鐘）有沒有問題：5 分鐘為單位、結束要晚於開始、最長 24 小時、開始日期在所屬日前後一天內。
    /// 沒問題回傳 null。
    /// </summary>
    private string? RangeError(DateOnly day, int startMin, int endMin)
    {
        if (startMin % 5 != 0 || endMin % 5 != 0) return L["時間以 5 分鐘為單位。"].Value;
        var (sd, st) = TaskTimeline.FromMinute(day, startMin);
        var (ed, et) = TaskTimeline.FromMinute(day, endMin);
        var problems = TimeInputRules.CheckRange(day, sd, st, ed, et);
        if (problems.Contains(TimeInputRules.RangeProblem.EndNotAfterStart)) return L["結束要晚於開始"].Value;
        if (problems.Contains(TimeInputRules.RangeProblem.TooLong)) return L["最長 24 小時"].Value;
        if (problems.Contains(TimeInputRules.RangeProblem.StartDateOutOfRange)) return L["開始日期要在所屬日期的前一天到後一天之間"].Value;
        return null;
    }

    /// <summary>把時間軸上的 startMin～endMin 存成工作的開始、結束日期＋時間。</summary>
    private static void SetSpan(WorkTask t, int startMin, int endMin)
    {
        (t.StartDate, t.StartTime) = TaskTimeline.FromMinute(t.WorkDate, startMin);
        (t.EndDate, t.EndTime) = TaskTimeline.FromMinute(t.WorkDate, endMin);
    }

    /// <summary>
    /// 每個人這天還能再加班幾分鐘：Day 依每日工時上限（班的上班時數－請假＋已登記的加班），
    /// Month 依每月加班上限（班別固定加班＋這個月已登記的加班）。可能是負的（已經超過）。
    /// attendances 要先載入 Overtimes、Leaves。
    /// </summary>
    public static async Task<Dictionary<string, OvertimeRoom>> OvertimeRooms(AppDbContext db, DateOnly day,
        IReadOnlyCollection<Attendance> attendances, IReadOnlyDictionary<string, ShiftType> shifts)
    {
        var first = new DateOnly(day.Year, day.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var emps = attendances.Select(a => a.EmpNo).ToList();
        var monthAtt = await db.Attendances.AsNoTracking().Where(a => a.WorkDate >= first && a.WorkDate <= last && emps.Contains(a.EmpNo)).ToListAsync();
        var monthOt = await db.Overtimes.AsNoTracking().Where(o => o.WorkDate >= first && o.WorkDate <= last && emps.Contains(o.EmpNo)).ToListAsync();
        var holidays = await db.HolidayDatesAsync(first, last);
        var totals = OvertimeCalculator.MonthTotals(monthAtt, monthOt, shifts, holidays);
        return attendances.ToDictionary(a => a.EmpNo, a =>
        {
            var (hours, cap) = OvertimeCalculator.DayHours(a, shifts, a.Overtimes, a.Leaves);
            var m = totals.GetValueOrDefault(a.EmpNo);
            // 國定假日：這天前 8 小時工作時數不計入月合計，新報的加班先用掉這個額度
            var freeMin = holidays.Contains(a.WorkDate)
                ? (int)Math.Floor(OvertimeCalculator.HolidayFree(OvertimeCalculator.HolidayDayHours(a, shifts, a.Overtimes)) * 60)
                : 0;
            return m is null
                ? new OvertimeRoom((int)Math.Floor((cap - hours) * 60), int.MaxValue, HolidayFreeMin: freeMin)
                : new OvertimeRoom((int)Math.Floor((cap - hours) * 60), (int)Math.Floor((m.Cap - m.Total) * 60) + freeMin, m.Total, m.Cap, m.AbnormalCap, m.FinalCap, freeMin);
        });
    }

    /// <summary>
    /// 在分配表上把整塊工作拖到別的時間或別人的直行：
    /// 有 startMin 時開始改成 startMin（時間軸上的分鐘，從所屬日 0 點算）、長度不變（派給好幾個人時所有人一起改）；
    /// to 和 from 不同時，把這筆工作從 from 轉給 to（其他一起做的人不變）。整個班的工作只能換人。
    /// overtime = true 時，超出 to 的班的部分幫他報加班（超過上限只提醒，照樣存）。
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int id, string from, string to, int? startMin, bool overtime = false)
    {
        var t = await db.Tasks.Include(x => x.Assignees).FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (startMin is { } s0 && s0 % 5 != 0)
            return BadRequest(L["時間以 5 分鐘為單位。"].Value);
        if (to != from)
        {
            if (t.Assignees.All(a => a.EmpNo != from)) return BadRequest(L["這筆工作原本沒有派給這個人。"].Value);
            if ((await WorkingAttendances(db, t.WorkDate)).All(a => a.EmpNo != to))
                return BadRequest(L["這個人這天沒有上班，不能派工作。"].Value);
            t.Assignees.RemoveAll(a => a.EmpNo == from);
            if (t.Assignees.All(a => a.EmpNo != to)) t.Assignees.Add(new TaskAssignee { EmpNo = to });
        }
        if (startMin is { } s && TaskSpan(t) is { } old)
        {
            if (RangeError(t.WorkDate, s, s + (old.End - old.Start)) is { } bad) return BadRequest(bad);
            SetSpan(t, s, s + (old.End - old.Start));
        }
        var plan = overtime ? await PlanOvertime(t.WorkDate, TaskSpan(t), to) : null;
        if (plan?.Conflict is { } conflict) return BadRequest(conflict);
        t.UpdatedAt = DateTime.UtcNow;
        var (ot, overlap) = await SaveTogether(() => ApplyOvertime(plan));
        if (overlap) return BadRequest(OverlapFallback);
        await Report(t.WorkDate, t.Id, to != from ? L["已轉派"].Value : L["已移動"].Value, ot, plan?.Warning);
        return Ok();
    }

    /// <summary>這筆工作在時間軸上的位置（從所屬日 0 點算）；整個班回傳 null。</summary>
    private static TimeSpanOnShift? TaskSpan(WorkTask t) =>
        t is { StartDate: { } sd, StartTime: { } st, EndDate: { } ed, EndTime: { } et }
            ? TaskTimeline.Span(t.WorkDate, sd, st, ed, et) : null;

    /// <summary>
    /// 複製一筆工作給某個人（在分配表上從色塊右上角「⋯ → 複製」，再點一格）：同一天、同樣的工作項目、產線、機台、說明，
    /// 只派給 emp 一個人。有帶 startMin 時從 startMin（時間軸上的分鐘）開始、長度不變；整個班的工作複製後也是整個班。
    /// overtime = true 時，超出 emp 的班的部分幫他報加班（超過上限只提醒，照樣存）。
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Copy(int id, string emp, int? startMin, bool overtime = false)
    {
        var t = await db.Tasks.FindAsync(id);
        if (t is null) return NotFound();
        if (startMin is { } s0 && s0 % 5 != 0)
            return BadRequest(L["時間以 5 分鐘為單位。"].Value);
        if ((await WorkingAttendances(db, t.WorkDate)).All(a => a.EmpNo != emp))
            return BadRequest(L["這個人這天沒有上班，不能派工作。"].Value);

        var now = DateTime.UtcNow;
        var copy = new WorkTask
        {
            WorkDate = t.WorkDate, ItemCode = t.ItemCode, LineCode = t.LineCode, EquipmentCode = t.EquipmentCode,
            Description = t.Description, StartDate = t.StartDate, StartTime = t.StartTime, EndDate = t.EndDate, EndTime = t.EndTime,
            CreatedAt = now, UpdatedAt = now
        };
        if (startMin is { } s && TaskSpan(t) is { } old)
        {
            if (RangeError(t.WorkDate, s, s + (old.End - old.Start)) is { } bad) return BadRequest(bad);
            SetSpan(copy, s, s + (old.End - old.Start));
        }
        var plan = overtime ? await PlanOvertime(copy.WorkDate, TaskSpan(copy), emp) : null;
        if (plan?.Conflict is { } conflict) return BadRequest(conflict);
        copy.Assignees.Add(new TaskAssignee { EmpNo = emp });
        db.Tasks.Add(copy);
        var (ot, overlap) = await SaveTogether(() => ApplyOvertime(plan));
        if (overlap) return BadRequest(OverlapFallback);
        await Report(copy.WorkDate, copy.Id, L["已複製"].Value, ot, plan?.Warning);
        return Ok();
    }

    /// <summary>每日備註：一天一段文字（交接、注意事項）；清空 = 刪掉。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveNote(DateOnly date, string? content)
    {
        var text = content?.Trim() ?? "";
        if (text.Length > 2000) text = text[..2000];
        var note = await db.DailyNotes.FindAsync(date);
        if (text.Length == 0)
        {
            if (note is not null) db.DailyNotes.Remove(note);
        }
        else if (note is null)
            db.DailyNotes.Add(new DailyNote { WorkDate = date, Content = text, UpdatedAt = DateTime.UtcNow });
        else
        {
            note.Content = text;
            note.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
        TempData["Message"] = text.Length == 0 ? L["已清除 {0} 的備註。", DateText.ShortDate(date)].Value : L["已儲存 {0} 的備註。", DateText.ShortDate(date)].Value;
        return BackToDay(date);
    }

    // ---------- 內部 ----------

    /// <summary>這天上班的人：有班別、出勤狀態算上班（整天請假、休息不算）。</summary>
    public static async Task<List<Attendance>> WorkingAttendances(AppDbContext db, DateOnly day)
    {
        var working = await db.AttendanceTypes.Where(t => t.IsWorking).Select(t => t.Code).ToListAsync();
        return await db.Attendances
            .Where(a => a.WorkDate == day && a.ShiftCode != null && working.Contains(a.AttendanceCode))
            .Include(a => a.Employee).Include(a => a.Leaves).Include(a => a.Overtimes)
            .AsSplitQuery()
            .OrderBy(a => a.EmpNo)
            .ToListAsync();
    }

    public static Task<List<WorkTask>> TasksOf(AppDbContext db, DateOnly day) => db.Tasks
        .Where(t => t.WorkDate == day)
        .Include(t => t.Item).ThenInclude(i => i!.Category)
        .Include(t => t.Line).Include(t => t.Equipment)
        .Include(t => t.Assignees).ThenInclude(x => x.Employee)
        .OrderBy(t => t.StartDate).ThenBy(t => t.StartTime).ThenBy(t => t.Id)
        .AsSplitQuery()
        .ToListAsync();

    /// <summary>
    /// 一天的分配表：這天上班的人依「班組＋班別」分組，每組從到班時間起每小時一列；
    /// 每個人的工作算出上下位置、重疊時並排、是否重疊或超出班；也標出休息和請假。
    /// 另外回傳沒出現在表上的工作（派的人這天已經沒上班）。顯示在工作分配首頁。
    /// </summary>
    public static async Task<(List<TaskShiftGroup> Groups, List<(WorkTask Task, string Label, string People)> Orphans)> BuildBoard(AppDbContext db, DateOnly day, IStringLocalizer L)
    {
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var leaveTypes = await db.LeaveTypes.ToDictionaryAsync(t => t.Code);
        var working = await WorkingAttendances(db, day);
        // 每個人這天還能加班幾分鐘（每日工時上限、每月加班上限）：拖到班外時問要不要報加班、表最多能往外長多少
        var rooms = await OvertimeRooms(db, day, working, shifts);
        var tasks = await TasksOf(db, day);

        var shown = new HashSet<int>();
        // 同一個班別時段的人（不管哪個班組）放在同一張表、並排，時間才對得齊
        var groups = working
            .GroupBy(a => a.ShiftCode!)
            .OrderBy(g => shifts[g.Key].AttendStart).ThenBy(g => g.Key)
            .Select(g =>
            {
                var shift = shifts[g.Key];
                var shiftSpan = TaskTimeline.Span(shift, null, null);
                // 加班的時段：表的時間範圍延長到涵蓋所有人的加班
                var ots = g.ToDictionary(a => a.EmpNo, a => a.Overtimes.OrderBy(o => o.StartDate).ThenBy(o => o.StartTime)
                    .Select(o => (Ot: o, Span: TaskTimeline.Span(o))).ToList());
                // 這組每個人的工作時段：範圍也要涵蓋，班外的工作才能照實際時間、整段高度畫出來
                var taskSpans = tasks.Where(t => t.Assignees.Any(x => ots.ContainsKey(x.EmpNo)))
                    .Select(t => TaskTimeline.Span(shift, t)).ToList();
                var window = TaskTimeline.Window(shift, ots.Values.SelectMany(l => l.Select(x => x.Span)).Concat(taskSpans));
                TimeMark Mark(TimeSpanOnShift span, string color, string title)
                {
                    var (top, height) = TaskTimeline.Percent(window, span);
                    return new TimeMark(top, height, color, title);
                }

                var people = g.OrderBy(a => a.CrewCode).ThenBy(a => a.EmpNo).Select(a =>
                {
                    var myOts = ots[a.EmpNo];
                    List<TimeSpanOnShift> allowed = [shiftSpan, .. myOts.Select(x => x.Span)];
                    var mine = tasks.Where(t => t.Assignees.Any(x => x.EmpNo == a.EmpNo)).ToList();
                    var spans = mine.Select(t => (t.Id, Span: TaskTimeline.Span(shift, t))).ToList();
                    var (lane, lanes) = TaskTimeline.Lanes(spans);
                    var clash = TaskTimeline.Overlapping(spans);
                    var bars = mine.Select(t =>
                    {
                        shown.Add(t.Id);
                        var span = spans.First(s => s.Id == t.Id).Span;
                        var (top, height) = TaskTimeline.Percent(window, span);
                        var others = t.Assignees.Where(x => x.EmpNo != a.EmpNo).Select(x => x.Employee?.Name ?? x.EmpNo).ToList();
                        var outside = !TaskTimeline.Covered(span, allowed);
                        var timeText = TaskTimeline.TimeText(t, L);
                        var title = $"{timeText}　{Label(t)}"
                            + (string.IsNullOrEmpty(t.Description) ? "" : $"\n{t.Description}")
                            + (others.Count > 0 ? "\n" + L["一起：{0}", string.Join(L["、"].Value, others)].Value : "")
                            + (clash.Contains(t.Id) ? "\n⚠ " + L["和這個人的其他工作時間重疊"].Value : "")
                            + (outside ? "\n⚠ " + (myOts.Count > 0
                                ? L["超出這個人的班 {0}和加班時間", TaskTimeline.Range(shift.AttendStart, shift.AttendEnd)].Value
                                : L["超出這個人的班 {0}", TaskTimeline.Range(shift.AttendStart, shift.AttendEnd)].Value) : "");
                        return new TaskBar(t.Id, top, height, lane[t.Id], clash.Contains(t.Id), outside,
                            t.Item?.Category?.Color ?? "#CCCCCC", timeText, TaskTimeline.IsWhole(t.StartTime, t.EndTime), Label(t), t.Description, title);
                    }).ToList();
                    var leaves = a.Leaves
                        .Select(l => Mark(TaskTimeline.Span(shift, l.StartTime, l.EndTime),
                            leaveTypes.GetValueOrDefault(l.LeaveCode)?.Color ?? "#F4B084",
                            $"{LocalizedName.Of(leaveTypes.GetValueOrDefault(l.LeaveCode), L["請假"].Value)} {TaskTimeline.Range(l.StartTime, l.EndTime)}"))
                        .Where(m => m.Height > 0).ToList();
                    var otMarks = myOts.Select(x => Mark(x.Span, "", L["加班 {0}", TimeRange.Text(x.Ot.StartDate, x.Ot.StartTime, x.Ot.EndDate, x.Ot.EndTime)].Value)).ToList();
                    return new TaskPersonColumn(a.EmpNo, a.Employee!.Name, a.CrewCode, bars, lanes, leaves, otMarks, allowed, rooms[a.EmpNo]);
                }).ToList();

                // 延長出來、不在班內的時段
                var off = new List<TimeMark>();
                if (window.Start < shiftSpan.Start) off.Add(Mark(new(window.Start, shiftSpan.Start), "", L["不在班內"].Value));
                if (window.End > shiftSpan.End) off.Add(Mark(new(shiftSpan.End, window.Start + TaskTimeline.HourCount(window) * 60), "", L["不在班內"].Value));
                // 標題註明加班把表延長到哪裡，例如「（加班到 20:30）」
                var allOt = ots.Values.SelectMany(l => l.Select(x => x.Span)).ToList();
                var notes = new List<string>();
                if (allOt.Count > 0 && allOt.Min(x => x.Start) < shiftSpan.Start) notes.Add(L["加班從 {0}", TaskTimeline.At(allOt.Min(x => x.Start)).ToString("HH:mm")].Value);
                if (allOt.Count > 0 && allOt.Max(x => x.End) > shiftSpan.End) notes.Add(L["加班到 {0}", TaskTimeline.At(allOt.Max(x => x.End)).ToString("HH:mm")].Value);
                var otText = notes.Count > 0 ? L["（{0}）", string.Join(L["、"].Value, notes)].Value : "";
                var breaks = BreakMarks(shift, L).Select(b => Mark(b.Span, "", b.Title)).ToList();
                // 拖曳超過表的上下緣時，表可以再長出來，最多到某個人的每日工時上限（JavaScript 一次長一列）
                var growMin = Math.Min(window.Start, g.Min(a => ots[a.EmpNo].Select(x => x.Span.Start).Append(shiftSpan.Start).Min() - Math.Max(0, rooms[a.EmpNo].Day)));
                var growMax = Math.Max(window.Start + TaskTimeline.HourCount(window) * 60, g.Max(a => ots[a.EmpNo].Select(x => x.Span.End).Append(shiftSpan.End).Max() + Math.Max(0, rooms[a.EmpNo].Day)));
                return new TaskShiftGroup(LocalizedName.Of(shift), $"{shift.AttendStart:HH\\:mm}–{shift.AttendEnd:HH\\:mm}{otText}", window.Start, growMin, growMax,
                    TaskTimeline.Hours(window), breaks, off, people);
            })
            .ToList();

        var orphans = tasks.Where(t => !shown.Contains(t.Id))
            .Select(t => (t, Label(t), string.Join("、", t.Assignees.Select(x => x.Employee?.Name ?? x.EmpNo))))
            .ToList();
        return (groups, orphans);
    }

    /// <summary>色塊上的字：「產線・機台・工作項目」，有填的才寫（例如只選產線就是「產線・工作項目」）。</summary>
    public static string Label(WorkTask t)
    {
        string?[] parts = [LocalizedName.Of(t.Line, t.LineCode!), LocalizedName.Of(t.Equipment, t.EquipmentCode!), LocalizedName.Of(t.Item, t.ItemCode!)];
        return string.Join("・", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>班別的休息時段（在班的時間軸上）。</summary>
    private static List<(TimeSpanOnShift Span, string Title)> BreakMarks(ShiftType s, IStringLocalizer L)
    {
        var list = new List<(TimeSpanOnShift, string)>();
        foreach (var (bs, be) in new[] { (s.Break1Start, s.Break1End), (s.Break2Start, s.Break2End) })
            if (bs is { } a && be is { } b)
                list.Add((TaskTimeline.Span(s, a, b), L["休息 {0}", TaskTimeline.Range(a, b)].Value));
        return list;
    }

    private async Task Validate(TaskInput input, List<string> kept, string? currentItem = null)
    {
        input.EmpNos = input.EmpNos.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().ToList();
        input.LineCode = Blank(input.LineCode);
        input.EquipmentCode = Blank(input.EquipmentCode);
        if (input.WholeShift) { input.StartDate = null; input.Start = null; input.EndDate = null; input.End = null; }
        else
        {
            if (input.StartDate is null) ModelState.AddModelError("Input.StartDate", L["請選開始日期"].Value);
            if (input.Start is null) ModelState.AddModelError("Input.Start", L["請填開始時間，或勾「整個班」"].Value);
            if (input.EndDate is null) ModelState.AddModelError("Input.EndDate", L["請選結束日期"].Value);
            if (input.End is null) ModelState.AddModelError("Input.End", L["請填結束時間，或勾「整個班」"].Value);
            foreach (var p in TimeInputRules.Check(input.Start, input.End, 5, allowSame: true))
                switch (p)
                {
                    case TimeInputRules.Problem.StartNotOnStep: ModelState.AddModelError("Input.Start", L["時間以 5 分鐘為單位"].Value); break;
                    case TimeInputRules.Problem.EndNotOnStep: ModelState.AddModelError("Input.End", L["時間以 5 分鐘為單位"].Value); break;
                }
            // 開始日期要在所屬日前後一天、結束晚於開始、最長 24 小時
            if (input.Date is { } day && input.StartDate is { } sd && input.Start is { } st && input.EndDate is { } ed && input.End is { } et)
                foreach (var p in TimeInputRules.CheckRange(day, sd, st, ed, et))
                    switch (p)
                    {
                        case TimeInputRules.RangeProblem.StartDateOutOfRange: ModelState.AddModelError("Input.StartDate", L["開始日期要在所屬日期的前一天到後一天之間"].Value); break;
                        case TimeInputRules.RangeProblem.EndNotAfterStart: ModelState.AddModelError("Input.End", L["結束要晚於開始"].Value); break;
                        case TimeInputRules.RangeProblem.TooLong: ModelState.AddModelError("Input.End", L["最長 24 小時"].Value); break;
                    }
        }

        var item = input.ItemCode is { } ic ? await db.TaskItems.Include(i => i.EquipTypes).FirstOrDefaultAsync(i => i.Code == ic) : null;
        if (item is null || (!item.IsActive && item.Code != currentItem))
            ModelState.AddModelError("Input.ItemCode", L["請選工作項目"].Value);

        if (input.LineCode is { } lc && !await db.Lines.AnyAsync(l => l.Code == lc))
            ModelState.AddModelError("Input.LineCode", L["產線不存在"].Value);
        if (input.EquipmentCode is { } ec)
        {
            var eq = await db.Equipments.FindAsync(ec);
            if (eq is null || eq.LineCode != input.LineCode)
                ModelState.AddModelError("Input.EquipmentCode", L["機台要屬於所選的產線"].Value);
            else if (item is not null && !TaskTimeline.Fits(item.EquipTypes.Select(t => t.EquipType).ToList(), eq.EquipType))
                ModelState.AddModelError("Input.ItemCode", L["{0} 不能用在 {1}（機台類型 {2}）", LocalizedName.Of(item), LocalizedName.Of(eq), eq.EquipType ?? ""].Value);
        }

        if (input.EmpNos.Count == 0) ModelState.AddModelError("Input.EmpNos", L["請至少選一個人"].Value);
        else if (input.Date is { } day)
        {
            var working = (await WorkingAttendances(db, day)).Select(a => a.EmpNo).ToHashSet();
            var off = input.EmpNos.Where(e => !working.Contains(e) && !kept.Contains(e)).ToList();
            if (off.Count > 0)
            {
                var names = await db.Employees.Where(e => off.Contains(e.EmpNo)).Select(e => e.Name).ToListAsync();
                ModelState.AddModelError("Input.EmpNos", L["這天沒有上班，不能派工作：{0}", string.Join(L["、"].Value, names.DefaultIfEmpty(string.Join(L["、"].Value, off)))].Value);
            }
        }
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void Apply(WorkTask t, TaskInput input, DateTime now)
    {
        t.WorkDate = input.Date!.Value;
        t.StartDate = input.WholeShift ? null : input.StartDate;
        t.StartTime = input.WholeShift ? null : input.Start;
        t.EndDate = input.WholeShift ? null : input.EndDate;
        t.EndTime = input.WholeShift ? null : input.End;
        t.ItemCode = input.ItemCode!;
        t.LineCode = input.LineCode;
        t.EquipmentCode = input.EquipmentCode;
        t.Description = Blank(input.Description);
        t.UpdatedAt = now;
        t.Assignees.RemoveAll(a => !input.EmpNos.Contains(a.EmpNo));
        foreach (var e in input.EmpNos.Where(e => t.Assignees.All(a => a.EmpNo != e)))
            t.Assignees.Add(new TaskAssignee { EmpNo = e });
    }

    /// <summary>存檔後的訊息：時間重疊、超出班的時間、加班超過上限都只提醒。</summary>
    private async Task Report(DateOnly day, int id, string verb, string? overtime = null, string? capWarning = null)
    {
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var tasks = await TasksOf(db, day);
        var task = tasks.First(t => t.Id == id);
        var att = await db.Attendances.Where(a => a.WorkDate == day).Include(a => a.Overtimes).ToDictionaryAsync(a => a.EmpNo);
        var warn = new List<string>();
        if (capWarning is not null) warn.Add(capWarning);
        foreach (var x in task.Assignees)
        {
            var name = x.Employee?.Name ?? x.EmpNo;
            if (!att.TryGetValue(x.EmpNo, out var a) || a.ShiftCode is not { } sc || !shifts.TryGetValue(sc, out var shift)) continue;
            var me = TaskTimeline.Span(shift, task);
            // 班的時間加上這天的加班時間都算在內
            List<TimeSpanOnShift> allowed = [TaskTimeline.Span(shift, null, null), .. a.Overtimes.Select(TaskTimeline.Span)];
            if (!TaskTimeline.Covered(me, allowed))
                warn.Add(a.Overtimes.Count > 0
                    ? L["{0} 的班是 {1}（加班 {2}），這筆工作超出了上班時間", name, TaskTimeline.Range(shift.AttendStart, shift.AttendEnd),
                        string.Join(L["、"].Value, a.Overtimes.OrderBy(o => o.StartDate).ThenBy(o => o.StartTime).Select(o => TimeRange.Text(o.StartDate, o.StartTime, o.EndDate, o.EndTime)))].Value
                    : L["{0} 的班是 {1}，這筆工作超出了上班時間", name, TaskTimeline.Range(shift.AttendStart, shift.AttendEnd)].Value);
            var clash = tasks.Where(t => t.Id != id && t.Assignees.Any(y => y.EmpNo == x.EmpNo)
                    && TaskTimeline.Span(shift, t).Overlaps(me))
                .Select(t => $"{TaskTimeline.TimeText(t, L)} {Label(t)}").ToList();
            if (clash.Count > 0) warn.Add(L["{0} 同時段還有：{1}", name, string.Join(L["、"].Value, clash)].Value);
        }
        TempData["Message"] = L["{0} {1} {2} {3}（{4} 人）。", verb, DateText.ShortDate(day), TaskTimeline.TimeText(task, L), Label(task), task.Assignees.Count].Value
            + (overtime is null ? "" : L["已登記 {0}。", overtime].Value);
        if (warn.Count > 0) TempData["Warning"] = L["提醒：{0}。", string.Join(L["；"].Value, warn)].Value;
    }

    private async Task<TaskFormModel> BuildForm(int? id, TaskInput input, List<string> kept)
    {
        var day = input.Date ?? Today;
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var leaveTypes = await db.LeaveTypes.ToDictionaryAsync(t => t.Code);
        var working = await WorkingAttendances(db, day);
        var otherTasks = (await TasksOf(db, day)).Where(t => t.Id != id).ToList();

        var groups = working
            .GroupBy(a => (a.CrewCode, Shift: a.ShiftCode!))
            .OrderBy(g => shifts[g.Key.Shift].AttendStart).ThenBy(g => g.Key.CrewCode)
            .Select(g =>
            {
                var shift = shifts[g.Key.Shift];
                return new TaskPeopleGroup(L["{0} 班　{1} {2}", g.Key.CrewCode, LocalizedName.Of(shift), TaskTimeline.Range(shift.AttendStart, shift.AttendEnd)].Value,
                    g.Select(a =>
                    {
                        var info = new List<string>();
                        info.AddRange(a.Leaves.OrderBy(l => l.StartTime).Select(l =>
                            $"{LocalizedName.Of(leaveTypes.GetValueOrDefault(l.LeaveCode), L["請假"].Value)} {TaskTimeline.Range(l.StartTime, l.EndTime)}"));
                        var n = otherTasks.Count(t => t.Assignees.Any(x => x.EmpNo == a.EmpNo));
                        if (n > 0) info.Add(L["已有 {0} 筆工作", n].Value);
                        return new TaskPerson(a.EmpNo, a.Employee!.Name, true, string.Join(L["，"].Value, info),
                            shift.AttendStart.ToString("HH:mm"), shift.AttendEnd.ToString("HH:mm"));
                    }).ToList());
            })
            .ToList();
        // 原本派的人這天已經沒上班：仍列出來，讓使用者可以取消勾選
        var missing = kept.Where(e => working.All(a => a.EmpNo != e)).ToList();
        if (missing.Count > 0)
        {
            var names = await db.Employees.Where(e => missing.Contains(e.EmpNo)).ToDictionaryAsync(e => e.EmpNo, e => e.Name);
            groups.Add(new TaskPeopleGroup(L["這天沒上班（原本有派）"].Value,
                missing.Select(e => new TaskPerson(e, names.GetValueOrDefault(e, e), false, L["這天沒上班"].Value)).ToList()));
        }

        var lines = await db.Lines.Where(l => l.IsActive || l.Code == input.LineCode).OrderBy(l => l.Code).ToListAsync();
        var equipments = await db.Equipments.Where(e => e.IsActive || e.Code == input.EquipmentCode)
            .OrderBy(e => e.Code)
            .Select(e => new { e.Code, e.LineCode, e.Name, e.NameEn, e.EquipType })
            .ToListAsync();
        var items = await db.TaskItems.Where(i => i.IsActive || i.Code == input.ItemCode)
            .Include(i => i.Category).Include(i => i.EquipTypes)
            .OrderBy(i => i.CategoryCode).ThenBy(i => i.Code)
            .ToListAsync();

        return new TaskFormModel
        {
            Id = id, Input = input, People = groups, Lines = lines,
            Equipments = equipments.Select(e => (object)new { code = e.Code, line = e.LineCode, name = LocalizedName.Of(e.Name, e.NameEn), type = e.EquipType }).ToList(),
            Items = items.Select(i => new
            {
                code = i.Code, name = LocalizedName.Of(i), cat = LocalizedName.Of(i.Category, i.CategoryCode),
                types = i.EquipTypes.Select(t => t.EquipType).ToArray()
            }).ToList()
        };
    }
}
