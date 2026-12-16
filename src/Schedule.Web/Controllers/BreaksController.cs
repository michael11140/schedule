using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Npgsql;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Controllers;

/// <summary>
/// 每日休息的新增、改時間（含移動）、刪除、恢復預排（要登入，之後改成 Editor）。工作分配表上的休息塊用 fetch 呼叫（帶 X-Requested-With: fetch，
/// 成功回 200、失敗回 400＋訊息）；也可以用一般表單送出（成功、失敗都導回那一天，訊息放在 TempData）。
/// 驗證：15 分鐘為單位、在這天的時間範圍內、一段最長 4 小時、同一個人的休息不能重疊。休息可以跟工作重疊，不擋。
/// 所有時數計算都不讀每日休息（F3）。
/// </summary>
[Authorize(Policy = Roles.EditorPolicy)]
public class BreaksController(AppDbContext db, IStringLocalizer<SharedResource> L) : Controller
{
    private bool Ajax => Request.Headers["X-Requested-With"] == "fetch";

    private IActionResult Done(DateOnly day, string message)
    {
        TempData["Message"] = message;
        return Ajax ? Ok() : Back(day);
    }

    private IActionResult Fail(DateOnly day, string message)
    {
        if (Ajax) return BadRequest(message);
        TempData["Error"] = message;
        return Back(day);
    }

    private RedirectToActionResult Back(DateOnly day) =>
        RedirectToAction("Index", "Today", new { date = day.ToString("yyyy-MM-dd") });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string emp, DateOnly date, TimeOnly start, TimeOnly end)
    {
        var (a, shift) = await LoadDay(emp, date);
        if (a is null || shift is null) return Fail(date, L["這個人這天沒有上班，不能新增休息。"].Value);
        if (await Problem(a, shift, start, end, null) is { } err) return Fail(date, err);

        var now = DateTime.UtcNow;
        db.DailyBreaks.Add(new DailyBreak { EmpNo = emp, WorkDate = date, StartTime = start, EndTime = end, CreatedAt = now, UpdatedAt = now });
        if (await SaveAsync() is { } conflict) return Fail(date, conflict);
        return Done(date, L["已新增 {0} {1} {2} 的休息。", a.Employee?.Name ?? emp, DateText.ShortDate(date), Text(start, end)].Value);
    }

    /// <summary>改時間（拖曳移動、拉上下緣、點兩下編輯都用這個）；人和日期不能改。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, TimeOnly start, TimeOnly end)
    {
        var b = await db.DailyBreaks.FindAsync(id);
        if (b is null) return NotFound();
        var (a, shift) = await LoadDay(b.EmpNo, b.WorkDate);
        if (a is null || shift is null) return Fail(b.WorkDate, L["這個人這天沒有上班，不能改休息。"].Value);
        if (await Problem(a, shift, start, end, id) is { } err) return Fail(b.WorkDate, err);

        b.StartTime = start;
        b.EndTime = end;
        b.UpdatedAt = DateTime.UtcNow;
        if (await SaveAsync() is { } conflict) return Fail(b.WorkDate, conflict);
        return Done(b.WorkDate, L["已調整 {0} {1} 的休息為 {2}。", a.Employee?.Name ?? b.EmpNo, DateText.ShortDate(b.WorkDate), Text(start, end)].Value);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var b = await db.DailyBreaks.Include(x => x.Attendance).ThenInclude(a => a!.Employee).FirstOrDefaultAsync(x => x.Id == id);
        if (b is null) return NotFound();
        db.DailyBreaks.Remove(b);
        await db.SaveChangesAsync();
        return Done(b.WorkDate, L["已刪除 {0} {1} {2} 的休息。", b.Attendance?.Employee?.Name ?? b.EmpNo, DateText.ShortDate(b.WorkDate), Text(b.StartTime, b.EndTime)].Value);
    }

    /// <summary>恢復預排：刪光這個人這天的休息，再照班別寫回。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(string emp, DateOnly date)
    {
        var (a, shift) = await LoadDay(emp, date);
        if (a is null || shift is null) return Fail(date, L["這個人這天沒有上班，沒有預排的休息。"].Value);

        var now = DateTime.UtcNow;
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        // 分兩次存：排除條件是逐筆檢查，新舊同時存在會互相撞
        if (a.Breaks.Count > 0)
        {
            db.DailyBreaks.RemoveRange(a.Breaks);
            await db.SaveChangesAsync();
        }
        db.DailyBreaks.AddRange(BreakPlan.FromShift(shift).Select(p => new DailyBreak
        {
            EmpNo = emp, WorkDate = date, StartTime = p.Start, EndTime = p.End, CreatedAt = now, UpdatedAt = now
        }));
        if (await SaveAsync() is { } conflict) return Fail(date, conflict);
        if (tx is not null) await tx.CommitAsync();
        return Done(date, L["已恢復 {0} {1} 的預排休息。", a.Employee?.Name ?? emp, DateText.ShortDate(date)].Value);
    }

    // ---------- 內部 ----------

    private static string Text(TimeOnly a, TimeOnly b) => TaskTimeline.Range(a, b);

    /// <summary>這天上班的出勤（有班別、出勤狀態算上班）和它的班別；不是上班日回傳 (null, null)。</summary>
    private async Task<(Attendance?, ShiftType?)> LoadDay(string emp, DateOnly date)
    {
        var a = await db.Attendances.Include(x => x.Employee).Include(x => x.Overtimes).Include(x => x.Breaks)
            .FirstOrDefaultAsync(x => x.EmpNo == emp && x.WorkDate == date);
        if (a?.ShiftCode is not { } code) return (null, null);
        if (!await db.AttendanceTypes.AnyAsync(t => t.Code == a.AttendanceCode && t.IsWorking)) return (null, null);
        return (a, await db.ShiftTypes.FindAsync(code));
    }

    /// <summary>驗證一段休息；有問題回傳訊息。ignoreId 是正在修改的那一筆（不跟自己比重疊）。</summary>
    private async Task<string?> Problem(Attendance a, ShiftType shift, TimeOnly start, TimeOnly end, int? ignoreId)
    {
        // 時間範圍要和分配表一樣：同班別這組所有人的加班、工作都算（見 TasksController.BuildBoard）
        var group = (await TasksController.WorkingAttendances(db, a.WorkDate)).Where(x => x.ShiftCode == a.ShiftCode).ToList();
        var empNos = group.Select(x => x.EmpNo).ToHashSet();
        var extra = group.SelectMany(x => x.Overtimes).Select(o => TaskTimeline.Span(shift, o.StartTime, o.EndTime)).ToList();
        extra.AddRange((await TasksController.TasksOf(db, a.WorkDate)).Where(t => t.Assignees.Any(x => empNos.Contains(x.EmpNo)))
            .Select(t => TaskTimeline.Span(shift, t.StartTime, t.EndTime)));
        var window = TaskTimeline.Window(shift, extra);
        if (BreakPlan.Validate(L, shift, window, start, end) is { } err) return err;

        // 跟同一個人其他休息比（含前後一天：跨夜的休息會蓋到隔天）
        var near = await db.DailyBreaks.AsNoTracking()
            .Where(b => b.EmpNo == a.EmpNo && b.WorkDate >= a.WorkDate.AddDays(-1) && b.WorkDate <= a.WorkDate.AddDays(1) && b.Id != (ignoreId ?? 0))
            .ToListAsync();
        if (near.FirstOrDefault(b => TimeRange.Overlaps(b.WorkDate, b.StartTime, b.EndTime, a.WorkDate, start, end)) is { } hit)
            return L["跟 {0} 的休息重疊了。", Text(hit.StartTime, hit.EndTime)].Value;
        return null;
    }

    /// <summary>存檔；資料庫的排除條件（23P01）擋下時回傳友善訊息，其他錯誤照常丟出去。</summary>
    private async Task<string?> SaveAsync()
    {
        try
        {
            await db.SaveChangesAsync();
            return null;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
        {
            return L["這段休息跟同一個人的其他休息時間重疊了。"].Value;
        }
    }
}
