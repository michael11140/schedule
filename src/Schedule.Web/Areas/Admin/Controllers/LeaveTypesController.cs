using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Areas.Admin.Controllers;

public class LeaveTypeInput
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

    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "顏色格式錯誤")] [Display(Name = "顏色")] // i18n-skip：DataAnnotations，key 在 en.resx
    public string Color { get; set; } = "#F4B084";

    [Display(Name = "使用中")]
    public bool IsActive { get; set; } = true;
}

/// <summary>設定 › 假別：名稱、格子顯示字、顏色。</summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class LeaveTypesController(AppDbContext db, IStringLocalizer<SharedResource> L) : Controller
{
    public async Task<IActionResult> Index()
    {
        var types = await db.LeaveTypes.OrderBy(t => t.Code == Codes.Attendance.Leave).ThenBy(t => t.Code).ToListAsync();
        ViewBag.Used = await db.Leaves.GroupBy(l => l.LeaveCode).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);
        return View(types);
    }

    [HttpGet]
    public IActionResult Create() => View("Edit", new LeaveTypeInput { IsNew = true });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LeaveTypeInput input)
    {
        input.IsNew = true;
        input.Code = input.Code.Trim().ToUpperInvariant();
        if (await db.LeaveTypes.AnyAsync(t => t.Code == input.Code))
            ModelState.AddModelError(nameof(input.Code), L["這個代碼已經存在"].Value);
        if (!ModelState.IsValid) return View("Edit", input);

        var t = new LeaveType { Code = input.Code };
        Apply(t, input);
        db.LeaveTypes.Add(t);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增 {0}", t.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var t = await db.LeaveTypes.FindAsync(id);
        if (t is null) return NotFound();
        return View(new LeaveTypeInput { Code = t.Code, Name = t.Name, NameEn = t.NameEn, ShortName = t.ShortName, Color = t.Color, IsActive = t.IsActive });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, LeaveTypeInput input)
    {
        var t = await db.LeaveTypes.FindAsync(id);
        if (t is null) return NotFound();
        input.Code = id;
        ModelState.Remove(nameof(input.Code));
        if (!ModelState.IsValid) return View(input);

        Apply(t, input);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已儲存 {0}", t.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var t = await db.LeaveTypes.FindAsync(id);
        if (t is null) return NotFound();
        if (await db.Leaves.AnyAsync(l => l.LeaveCode == id))
        {
            TempData["Error"] = L["{0} 已經有請假紀錄，不能刪除；不再使用請取消「使用中」。", t.Name].Value;
            return RedirectToAction(nameof(Edit), new { id });
        }
        db.LeaveTypes.Remove(t);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除 {0}", t.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    private static void Apply(LeaveType t, LeaveTypeInput i)
    {
        t.Name = i.Name.Trim();
        t.NameEn = string.IsNullOrWhiteSpace(i.NameEn) ? null : i.NameEn.Trim();
        t.ShortName = string.IsNullOrWhiteSpace(i.ShortName) ? null : i.ShortName.Trim();
        t.Color = i.Color.ToUpperInvariant();
        t.IsActive = i.IsActive;
    }
}
