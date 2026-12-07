using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Areas.Admin.Controllers;

public class ShiftInput
{
    public bool IsNew { get; set; }

    [Required(ErrorMessage = "請輸入代碼")] [StringLength(20)] [Display(Name = "代碼")]
    [RegularExpression(SettingsRules.CodePattern, ErrorMessage = SettingsRules.CodeMessage)]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "請輸入名稱")] [StringLength(50)] [Display(Name = "名稱")]
    public string Name { get; set; } = "";

    [StringLength(2, ErrorMessage = "格子顯示字最多 2 個字")] [Display(Name = "格子顯示字")]
    public string? ShortName { get; set; }

    [Required(ErrorMessage = "請輸入到班時間")] public TimeOnly? AttendStart { get; set; }
    [Required(ErrorMessage = "請輸入離班時間")] public TimeOnly? AttendEnd { get; set; }
    [Required(ErrorMessage = "請輸入正常工時開始")] public TimeOnly? RegularStart { get; set; }
    [Required(ErrorMessage = "請輸入正常工時結束")] public TimeOnly? RegularEnd { get; set; }
    public TimeOnly? FixedOtStart { get; set; }
    public TimeOnly? FixedOtEnd { get; set; }
    public TimeOnly? Break1Start { get; set; }
    public TimeOnly? Break1End { get; set; }
    public TimeOnly? Break2Start { get; set; }
    public TimeOnly? Break2End { get; set; }

    [Range(0, 999, ErrorMessage = "月加班上限要在 0～999 小時")] [Display(Name = "每月加班上限（小時）")]
    public decimal MonthlyOtCap { get; set; } = 46;

    [Range(1, 24, ErrorMessage = "每日工時上限要在 1～24 小時")] [Display(Name = "每日工時上限（小時）")]
    public decimal DailyHourCap { get; set; } = 12;

    [Display(Name = "國定假日要出勤")]
    public bool WorksOnHolidays { get; set; } = true;

    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "顏色格式錯誤")] [Display(Name = "顏色")]
    public string Color { get; set; } = "#CCCCCC";

    [Display(Name = "使用中")]
    public bool IsActive { get; set; } = true;
}

/// <summary>設定 › 班別時段。</summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class ShiftsController(AppDbContext db, ScheduleGenerator generator) : Controller
{
    public async Task<IActionResult> Index()
        => View(await db.ShiftTypes.OrderBy(s => s.AttendStart).ThenBy(s => s.Code).ToListAsync());

    [HttpGet]
    public IActionResult Create() => View("Edit", new ShiftInput { IsNew = true });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ShiftInput input)
    {
        input.IsNew = true;
        input.Code = input.Code.Trim();
        if (await db.ShiftTypes.AnyAsync(s => s.Code == input.Code))
            ModelState.AddModelError(nameof(input.Code), "這個代碼已經存在");
        Validate(input);
        if (!ModelState.IsValid) return View("Edit", input);

        var s = new ShiftType { Code = input.Code };
        Apply(s, input);
        db.ShiftTypes.Add(s);
        await db.SaveChangesAsync();
        TempData["Message"] = $"已新增 {s.Name}";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var s = await db.ShiftTypes.FindAsync(id);
        if (s is null) return NotFound();
        return View(new ShiftInput
        {
            Code = s.Code, Name = s.Name, ShortName = s.ShortName,
            AttendStart = s.AttendStart, AttendEnd = s.AttendEnd, RegularStart = s.RegularStart, RegularEnd = s.RegularEnd,
            FixedOtStart = s.FixedOtStart, FixedOtEnd = s.FixedOtEnd,
            Break1Start = s.Break1Start, Break1End = s.Break1End, Break2Start = s.Break2Start, Break2End = s.Break2End,
            MonthlyOtCap = s.MonthlyOtCap, DailyHourCap = s.DailyHourCap, WorksOnHolidays = s.WorksOnHolidays, Color = s.Color, IsActive = s.IsActive
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, ShiftInput input)
    {
        var s = await db.ShiftTypes.FindAsync(id);
        if (s is null) return NotFound();
        input.Code = id;
        ModelState.Remove(nameof(input.Code));
        Validate(input);
        if (!ModelState.IsValid) return View(input);

        var holidayRuleChanged = s.WorksOnHolidays != input.WorksOnHolidays;
        var oldBreakPlan = BreakPlan.FromShift(s);
        Apply(s, input);
        await db.SaveChangesAsync();
        var msg = $"已儲存 {s.Name}";
        // 休息時間改了：今天以後、沒調整過休息的天，照新的休息時間重寫
        if (BreakPlan.IsAdjusted(oldBreakPlan, BreakPlan.FromShift(s)))
            msg += $"；休息時間改了，已重寫 {await generator.RewriteShiftBreaksAsync(s, oldBreakPlan)} 人天的每日休息（調整過的不動）";
        if (holidayRuleChanged)
            msg += $"；國定假日出勤改了，已重算所有國定假日的班表（{await generator.RegenerateDaysAsync()} 人天有變動，手動改過的不動）";
        TempData["Message"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var s = await db.ShiftTypes.FindAsync(id);
        if (s is null) return NotFound();
        if (await db.EmployeeCrews.AnyAsync(p => p.ShiftCode == id) || await db.Attendances.AnyAsync(a => a.ShiftCode == id))
        {
            TempData["Error"] = $"{s.Name} 已經有人員或班表使用，不能刪除；不再使用請取消「使用中」。";
            return RedirectToAction(nameof(Edit), new { id });
        }
        db.ShiftTypes.Remove(s);
        await db.SaveChangesAsync();
        TempData["Message"] = $"已刪除 {s.Name}";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>選填的時段要「開始、結束」都填或都不填；開始不能等於結束（跨午夜可以，例如 20:00–08:00）。</summary>
    private void Validate(ShiftInput i)
    {
        Pair(i.AttendStart, i.AttendEnd, "到班～離班", required: true);
        Pair(i.RegularStart, i.RegularEnd, "正常工時", required: true);
        Pair(i.FixedOtStart, i.FixedOtEnd, "固定加班");
        Pair(i.Break1Start, i.Break1End, "休息 1");
        Pair(i.Break2Start, i.Break2End, "休息 2");
        if (i.Break2Start is not null && i.Break1Start is null)
            ModelState.AddModelError("", "請先填休息 1，再填休息 2");
    }

    private void Pair(TimeOnly? start, TimeOnly? end, string label, bool required = false)
    {
        if (start is null && end is null) return;
        if (start is null || end is null)
            ModelState.AddModelError("", $"{label}：開始和結束要一起填" + (required ? "" : "，或兩個都留空"));
        else if (start == end)
            ModelState.AddModelError("", $"{label}：開始和結束不能一樣");
    }

    private static void Apply(ShiftType s, ShiftInput i)
    {
        s.Name = i.Name.Trim();
        s.ShortName = string.IsNullOrWhiteSpace(i.ShortName) ? null : i.ShortName.Trim();
        s.AttendStart = i.AttendStart!.Value;
        s.AttendEnd = i.AttendEnd!.Value;
        s.RegularStart = i.RegularStart!.Value;
        s.RegularEnd = i.RegularEnd!.Value;
        s.FixedOtStart = i.FixedOtStart;
        s.FixedOtEnd = i.FixedOtEnd;
        s.Break1Start = i.Break1Start;
        s.Break1End = i.Break1End;
        s.Break2Start = i.Break2Start;
        s.Break2End = i.Break2End;
        s.MonthlyOtCap = i.MonthlyOtCap;
        s.DailyHourCap = i.DailyHourCap;
        s.WorksOnHolidays = i.WorksOnHolidays;
        s.Color = i.Color.ToUpperInvariant();
        s.IsActive = i.IsActive;
    }
}
