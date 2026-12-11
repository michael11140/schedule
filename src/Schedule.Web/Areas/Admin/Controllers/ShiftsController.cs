using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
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

    [StringLength(50)] [Display(Name = "英文名稱")]
    public string? NameEn { get; set; }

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

    [Range(0, 999, ErrorMessage = "異常上限要在 0～999 小時")] [Display(Name = "異常上限（小時）")]
    public decimal AbnormalOtCap { get; set; } = 60;

    [Range(0, 999, ErrorMessage = "最終上限要在 0～999 小時")] [Display(Name = "最終上限（小時）")]
    public decimal FinalOtCap { get; set; } = 80;

    [Range(1, 24, ErrorMessage = "每日工時上限要在 1～24 小時")] [Display(Name = "每日工時上限（小時）")]
    public decimal DailyHourCap { get; set; } = 12;

    [Display(Name = "國定假日要出勤")]
    public bool WorksOnHolidays { get; set; } = true;

    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "顏色格式錯誤")] [Display(Name = "顏色")] // i18n-skip：DataAnnotations，key 在 en.resx
    public string Color { get; set; } = "#CCCCCC";

    [Display(Name = "使用中")]
    public bool IsActive { get; set; } = true;
}

/// <summary>設定 › 班別時段。</summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class ShiftsController(AppDbContext db, ScheduleGenerator generator, IStringLocalizer<SharedResource> L) : Controller
{
    public async Task<IActionResult> Index()
        => View(await db.ShiftTypes.OrderBy(s => s.AttendStart).ThenBy(s => s.Code).ToListAsync());

    [HttpGet]
    public async Task<IActionResult> Create(string? copyFrom)
    {
        // 從既有班別複製：所有欄位帶入、代碼留空；找不到原班別就當一般新增
        var src = string.IsNullOrWhiteSpace(copyFrom) ? null : await db.ShiftTypes.AsNoTracking().FirstOrDefaultAsync(s => s.Code == copyFrom);
        return View("Edit", src is null ? new ShiftInput { IsNew = true } : ShiftCopy.FromShift(src));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ShiftInput input)
    {
        input.IsNew = true;
        input.Code = input.Code.Trim();
        if (await db.ShiftTypes.AnyAsync(s => s.Code == input.Code))
            ModelState.AddModelError(nameof(input.Code), L["這個代碼已經存在"].Value);
        Validate(input);
        if (!ModelState.IsValid) return View("Edit", input);

        var s = new ShiftType { Code = input.Code };
        Apply(s, input);
        db.ShiftTypes.Add(s);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增 {0}", s.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var s = await db.ShiftTypes.FindAsync(id);
        if (s is null) return NotFound();
        return View(ShiftCopy.ToInput(s));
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
        var msg = L["已儲存 {0}", s.Name].Value;
        // 休息時間改了：今天以後、沒調整過休息的天，照新的休息時間重寫
        if (BreakPlan.IsAdjusted(oldBreakPlan, BreakPlan.FromShift(s)))
            msg += L["；休息時間改了，已重寫 {0} 人天的每日休息（調整過的不動）", await generator.RewriteShiftBreaksAsync(s, oldBreakPlan)].Value;
        if (holidayRuleChanged)
            msg += L["；國定假日出勤改了，已重算所有國定假日的班表（{0} 人天有變動，手動改過的不動）", await generator.RegenerateDaysAsync()].Value;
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
            TempData["Error"] = L["{0} 已經有人員或班表使用，不能刪除；不再使用請取消「使用中」。", s.Name].Value;
            return RedirectToAction(nameof(Edit), new { id });
        }
        db.ShiftTypes.Remove(s);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除 {0}", s.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>選填的時段要「開始、結束」都填或都不填；開始不能等於結束（跨午夜可以，例如 20:00–08:00）。錯誤顯示在那一列的欄位下面。</summary>
    private void Validate(ShiftInput i)
    {
        Pair(i.AttendStart, i.AttendEnd, nameof(ShiftInput.AttendStart), nameof(ShiftInput.AttendEnd), L["到班～離班"].Value, required: true);
        Pair(i.RegularStart, i.RegularEnd, nameof(ShiftInput.RegularStart), nameof(ShiftInput.RegularEnd), L["正常工時"].Value, required: true);
        Pair(i.FixedOtStart, i.FixedOtEnd, nameof(ShiftInput.FixedOtStart), nameof(ShiftInput.FixedOtEnd), L["固定加班"].Value);
        Pair(i.Break1Start, i.Break1End, nameof(ShiftInput.Break1Start), nameof(ShiftInput.Break1End), L["休息 1"].Value);
        Pair(i.Break2Start, i.Break2End, nameof(ShiftInput.Break2Start), nameof(ShiftInput.Break2End), L["休息 2"].Value);
        switch (ShiftRules.CheckCaps(i.MonthlyOtCap, i.AbnormalOtCap, i.FinalOtCap))
        {
            case ShiftRules.CapCheck.AbnormalBelowCap:
                ModelState.AddModelError(nameof(ShiftInput.AbnormalOtCap), L["異常上限不能小於每月加班上限"].Value);
                break;
            case ShiftRules.CapCheck.FinalBelowAbnormal:
                ModelState.AddModelError(nameof(ShiftInput.FinalOtCap), L["最終上限不能小於異常上限"].Value);
                break;
        }
        if (ShiftRules.Break2NeedsBreak1(i.Break1Start, i.Break2Start))
            ModelState.AddModelError(nameof(ShiftInput.Break1Start), L["請先填休息 1，再填休息 2"].Value);
    }

    private void Pair(TimeOnly? start, TimeOnly? end, string startKey, string endKey, string label, bool required = false)
    {
        switch (ShiftRules.CheckPair(start, end))
        {
            case ShiftRules.PairCheck.Incomplete:
                ModelState.AddModelError(start is null ? startKey : endKey,
                    required ? L["{0}：開始和結束要一起填", label].Value : L["{0}：開始和結束要一起填，或兩個都留空", label].Value);
                break;
            case ShiftRules.PairCheck.Same:
                ModelState.AddModelError(endKey, L["{0}：開始和結束不能一樣", label].Value);
                break;
        }
    }

    private static void Apply(ShiftType s, ShiftInput i)
    {
        s.Name = i.Name.Trim();
        s.NameEn = string.IsNullOrWhiteSpace(i.NameEn) ? null : i.NameEn.Trim();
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
        s.AbnormalOtCap = i.AbnormalOtCap;
        s.FinalOtCap = i.FinalOtCap;
        s.DailyHourCap = i.DailyHourCap;
        s.WorksOnHolidays = i.WorksOnHolidays;
        s.Color = i.Color.ToUpperInvariant();
        s.IsActive = i.IsActive;
    }
}
