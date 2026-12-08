using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Areas.Admin.Controllers;

public class LineInput
{
    public bool IsNew { get; set; }

    [Required(ErrorMessage = "請輸入代碼")] [StringLength(30)] [Display(Name = "代碼")]
    [RegularExpression(SettingsRules.CodePattern, ErrorMessage = SettingsRules.CodeMessage)]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "請輸入名稱")] [StringLength(50)] [Display(Name = "名稱")]
    public string Name { get; set; } = "";

    [StringLength(50)] [Display(Name = "英文名稱")]
    public string? NameEn { get; set; }

    [StringLength(20)] [Display(Name = "區域")]
    public string? Area { get; set; }

    [Display(Name = "使用中")]
    public bool IsActive { get; set; } = true;
}

public class EquipmentInput
{
    public bool IsNew { get; set; }

    [Required(ErrorMessage = "請輸入代碼")] [StringLength(30)] [Display(Name = "代碼")]
    [RegularExpression(SettingsRules.CodePattern, ErrorMessage = SettingsRules.CodeMessage)]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "請選產線")] [Display(Name = "產線")]
    public string LineCode { get; set; } = "";

    [Required(ErrorMessage = "請輸入名稱")] [StringLength(50)] [Display(Name = "名稱")]
    public string Name { get; set; } = "";

    [StringLength(50)] [Display(Name = "英文名稱")]
    public string? NameEn { get; set; }

    [StringLength(30)] [Display(Name = "機台類型")]
    public string? EquipType { get; set; }

    [Display(Name = "使用中")]
    public bool IsActive { get; set; } = true;
}

/// <summary>設定 › 產線與機台：左邊產線、右邊該產線的機台。工作分配時先選產線、再選機台。</summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class LinesController(AppDbContext db, IStringLocalizer<SharedResource> L) : Controller
{
    public async Task<IActionResult> Index(string? line)
    {
        var lines = await db.Lines.Include(l => l.Equipments).OrderBy(l => l.Code).ToListAsync();
        ViewBag.Selected = lines.FirstOrDefault(l => l.Code == line) ?? lines.FirstOrDefault();
        return View(lines);
    }

    // ---------- 產線 ----------

    [HttpGet]
    public IActionResult CreateLine() => View("Line", new LineInput { IsNew = true });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateLine(LineInput input)
    {
        input.IsNew = true;
        input.Code = input.Code.Trim();
        if (await db.Lines.AnyAsync(l => l.Code == input.Code))
            ModelState.AddModelError(nameof(input.Code), L["這個代碼已經存在"].Value);
        if (!ModelState.IsValid) return View("Line", input);

        db.Lines.Add(new Line { Code = input.Code, Name = input.Name.Trim(), NameEn = Clean(input.NameEn), Area = Clean(input.Area), IsActive = input.IsActive });
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增產線 {0}", input.Name].Value;
        return RedirectToAction(nameof(Index), new { line = input.Code });
    }

    [HttpGet]
    public async Task<IActionResult> EditLine(string id)
    {
        var l = await db.Lines.FindAsync(id);
        if (l is null) return NotFound();
        return View("Line", new LineInput { Code = l.Code, Name = l.Name, NameEn = l.NameEn, Area = l.Area, IsActive = l.IsActive });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditLine(string id, LineInput input)
    {
        var l = await db.Lines.FindAsync(id);
        if (l is null) return NotFound();
        input.Code = id;
        ModelState.Remove(nameof(input.Code));
        if (!ModelState.IsValid) return View("Line", input);

        l.Name = input.Name.Trim();
        l.NameEn = Clean(input.NameEn);
        l.Area = Clean(input.Area);
        l.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        TempData["Message"] = L["已儲存產線 {0}", l.Name].Value;
        return RedirectToAction(nameof(Index), new { line = id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteLine(string id)
    {
        var l = await db.Lines.FindAsync(id);
        if (l is null) return NotFound();
        if (await db.Equipments.AnyAsync(e => e.LineCode == id))
        {
            TempData["Error"] = L["產線 {0} 底下還有機台，不能刪除；不再使用請取消「使用中」。", l.Name].Value;
            return RedirectToAction(nameof(EditLine), new { id });
        }
        if (await db.Tasks.AnyAsync(t => t.LineCode == id))
        {
            TempData["Error"] = L["產線 {0} 已經排過工作，不能刪除；不再使用請取消「使用中」。", l.Name].Value;
            return RedirectToAction(nameof(EditLine), new { id });
        }
        db.Lines.Remove(l);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除產線 {0}", l.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    // ---------- 機台 ----------

    [HttpGet]
    public async Task<IActionResult> CreateEquipment(string? line)
    {
        await FillChoices();
        return View("Equipment", new EquipmentInput { IsNew = true, LineCode = line ?? "" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateEquipment(EquipmentInput input)
    {
        input.IsNew = true;
        input.Code = input.Code.Trim();
        if (await db.Equipments.AnyAsync(e => e.Code == input.Code))
            ModelState.AddModelError(nameof(input.Code), L["這個代碼已經存在（機台代碼在所有產線之間不能重複）"].Value);
        if (!await db.Lines.AnyAsync(l => l.Code == input.LineCode))
            ModelState.AddModelError(nameof(input.LineCode), L["請選產線"].Value);
        if (!ModelState.IsValid) { await FillChoices(); return View("Equipment", input); }

        var e = new Equipment { Code = input.Code, LineCode = input.LineCode };
        Apply(e, input);
        db.Equipments.Add(e);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增機台 {0}", e.Name].Value;
        return RedirectToAction(nameof(Index), new { line = e.LineCode });
    }

    [HttpGet]
    public async Task<IActionResult> EditEquipment(string id)
    {
        var e = await db.Equipments.FindAsync(id);
        if (e is null) return NotFound();
        await FillChoices();
        return View("Equipment", new EquipmentInput
        {
            Code = e.Code, LineCode = e.LineCode, Name = e.Name, NameEn = e.NameEn, EquipType = e.EquipType, IsActive = e.IsActive
        });
    }

    /// <summary>產線建立後不能改（排過的工作用「產線＋機台」一起指到這台機台）。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditEquipment(string id, EquipmentInput input)
    {
        var e = await db.Equipments.FindAsync(id);
        if (e is null) return NotFound();
        input.Code = id;
        input.LineCode = e.LineCode;
        ModelState.Remove(nameof(input.Code));
        ModelState.Remove(nameof(input.LineCode));
        if (!ModelState.IsValid) { await FillChoices(); return View("Equipment", input); }

        Apply(e, input);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已儲存機台 {0}", e.Name].Value;
        return RedirectToAction(nameof(Index), new { line = e.LineCode });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteEquipment(string id)
    {
        var e = await db.Equipments.FindAsync(id);
        if (e is null) return NotFound();
        if (await db.Tasks.AnyAsync(t => t.EquipmentCode == id))
        {
            TempData["Error"] = L["{0} 已經排過工作，不能刪除；不再使用請取消「使用中」。", e.Name].Value;
            return RedirectToAction(nameof(EditEquipment), new { id });
        }
        db.Equipments.Remove(e);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除機台 {0}", e.Name].Value;
        return RedirectToAction(nameof(Index), new { line = e.LineCode });
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void Apply(Equipment e, EquipmentInput input)
    {
        e.Name = input.Name.Trim();
        e.NameEn = Clean(input.NameEn);
        e.EquipType = Clean(input.EquipType);
        e.IsActive = input.IsActive;
    }

    /// <summary>產線下拉，和機台類型的建議清單（已經用過的類型：機台上的、工作項目設定的）。</summary>
    private async Task FillChoices()
    {
        var lines = await db.Lines.OrderBy(l => l.Code).Select(l => new { l.Code, l.Name, l.NameEn, l.IsActive }).ToListAsync();
        ViewBag.Lines = new SelectList(lines.Select(l => new { l.Code, Label = LocalizedName.Of(l.Name, l.NameEn) + (l.IsActive ? "" : L["（停用）"].Value) }).ToList(), "Code", "Label");
        var used = await db.Equipments.Where(e => e.EquipType != null).Select(e => e.EquipType!).ToListAsync();
        var fromItems = await db.TaskItemEquipTypes.Select(t => t.EquipType).ToListAsync();
        ViewBag.EquipTypes = used.Concat(fromItems).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
    }
}
