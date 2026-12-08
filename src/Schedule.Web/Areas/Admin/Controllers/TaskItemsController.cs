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

public class TaskCategoryInput
{
    public bool IsNew { get; set; }

    [Required(ErrorMessage = "請輸入代碼")] [StringLength(20)] [Display(Name = "代碼")]
    [RegularExpression(SettingsRules.CodePattern, ErrorMessage = SettingsRules.CodeMessage)]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "請輸入名稱")] [StringLength(50)] [Display(Name = "名稱")]
    public string Name { get; set; } = "";

    [StringLength(50)] [Display(Name = "英文名稱")]
    public string? NameEn { get; set; }

    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "顏色格式錯誤")] [Display(Name = "顏色")] // i18n-skip：DataAnnotations，key 在 en.resx
    public string Color { get; set; } = "#CCCCCC";

    [Display(Name = "使用中")]
    public bool IsActive { get; set; } = true;
}

public class TaskItemInput
{
    public bool IsNew { get; set; }

    [Required(ErrorMessage = "請輸入代碼")] [StringLength(30)] [Display(Name = "代碼")]
    [RegularExpression(SettingsRules.CodePattern, ErrorMessage = SettingsRules.CodeMessage)]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "請選類別")] [Display(Name = "類別")]
    public string CategoryCode { get; set; } = "";

    [Required(ErrorMessage = "請輸入名稱")] [StringLength(50)] [Display(Name = "名稱")]
    public string Name { get; set; } = "";

    [StringLength(50)] [Display(Name = "英文名稱")]
    public string? NameEn { get; set; }

    /// <summary>勾選的既有機台類型；都沒勾也沒新增 = 不限。</summary>
    [Display(Name = "適用機台類型")]
    public List<string> EquipTypeChoices { get; set; } = [];

    /// <summary>新增的機台類型，用逗號分開。</summary>
    [StringLength(300)] [Display(Name = "＋新增類型")]
    public string? NewEquipTypes { get; set; }

    [Display(Name = "使用中")]
    public bool IsActive { get; set; } = true;
}

/// <summary>設定 › 工作項目：左邊類別、右邊該類別的項目。</summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class TaskItemsController(AppDbContext db, IStringLocalizer<SharedResource> L) : Controller
{
    public async Task<IActionResult> Index(string? cat)
    {
        var cats = await db.TaskCategories.Include(c => c.Items).ThenInclude(i => i.EquipTypes)
            .OrderBy(c => c.Code).ToListAsync();
        ViewBag.Selected = cats.FirstOrDefault(c => c.Code == cat) ?? cats.FirstOrDefault();
        return View(cats);
    }

    // ---------- 類別 ----------

    [HttpGet]
    public IActionResult CreateCategory() => View("Category", new TaskCategoryInput { IsNew = true });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCategory(TaskCategoryInput input)
    {
        input.IsNew = true;
        input.Code = input.Code.Trim();
        if (await db.TaskCategories.AnyAsync(c => c.Code == input.Code))
            ModelState.AddModelError(nameof(input.Code), L["這個代碼已經存在"].Value);
        if (!ModelState.IsValid) return View("Category", input);

        db.TaskCategories.Add(new TaskCategory
        {
            Code = input.Code, Name = input.Name.Trim(), NameEn = string.IsNullOrWhiteSpace(input.NameEn) ? null : input.NameEn.Trim(), Color = input.Color.ToUpperInvariant(), IsActive = input.IsActive
        });
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增類別 {0}", input.Name].Value;
        return RedirectToAction(nameof(Index), new { cat = input.Code });
    }

    [HttpGet]
    public async Task<IActionResult> EditCategory(string id)
    {
        var c = await db.TaskCategories.FindAsync(id);
        if (c is null) return NotFound();
        return View("Category", new TaskCategoryInput { Code = c.Code, Name = c.Name, NameEn = c.NameEn, Color = c.Color, IsActive = c.IsActive });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditCategory(string id, TaskCategoryInput input)
    {
        var c = await db.TaskCategories.FindAsync(id);
        if (c is null) return NotFound();
        input.Code = id;
        ModelState.Remove(nameof(input.Code));
        if (!ModelState.IsValid) return View("Category", input);

        c.Name = input.Name.Trim();
        c.NameEn = string.IsNullOrWhiteSpace(input.NameEn) ? null : input.NameEn.Trim();
        c.Color = input.Color.ToUpperInvariant();
        c.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        TempData["Message"] = L["已儲存類別 {0}", c.Name].Value;
        return RedirectToAction(nameof(Index), new { cat = id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteCategory(string id)
    {
        var c = await db.TaskCategories.FindAsync(id);
        if (c is null) return NotFound();
        if (await db.TaskItems.AnyAsync(i => i.CategoryCode == id))
        {
            TempData["Error"] = L["類別 {0} 底下還有項目，不能刪除；不再使用請取消「使用中」。", c.Name].Value;
            return RedirectToAction(nameof(EditCategory), new { id });
        }
        db.TaskCategories.Remove(c);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除類別 {0}", c.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    // ---------- 項目 ----------

    [HttpGet]
    public async Task<IActionResult> CreateItem(string? cat)
    {
        await FillChoices();
        return View("Item", new TaskItemInput { IsNew = true, CategoryCode = cat ?? "" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateItem(TaskItemInput input)
    {
        input.IsNew = true;
        input.Code = input.Code.Trim();
        if (await db.TaskItems.AnyAsync(i => i.Code == input.Code))
            ModelState.AddModelError(nameof(input.Code), L["這個代碼已經存在"].Value);
        if (!await db.TaskCategories.AnyAsync(c => c.Code == input.CategoryCode))
            ModelState.AddModelError(nameof(input.CategoryCode), L["請選類別"].Value);
        if (!ModelState.IsValid) { await FillChoices(); return View("Item", input); }

        var item = new TaskItem { Code = input.Code };
        Apply(item, input);
        db.TaskItems.Add(item);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增項目 {0}", item.Name].Value;
        return RedirectToAction(nameof(Index), new { cat = item.CategoryCode });
    }

    [HttpGet]
    public async Task<IActionResult> EditItem(string id)
    {
        var i = await db.TaskItems.Include(x => x.EquipTypes).FirstOrDefaultAsync(x => x.Code == id);
        if (i is null) return NotFound();
        await FillChoices();
        return View("Item", new TaskItemInput
        {
            Code = i.Code, CategoryCode = i.CategoryCode, Name = i.Name, NameEn = i.NameEn, IsActive = i.IsActive,
            EquipTypeChoices = i.EquipTypes.Select(t => t.EquipType).Order().ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditItem(string id, TaskItemInput input)
    {
        var item = await db.TaskItems.Include(x => x.EquipTypes).FirstOrDefaultAsync(x => x.Code == id);
        if (item is null) return NotFound();
        input.Code = id;
        ModelState.Remove(nameof(input.Code));
        if (!await db.TaskCategories.AnyAsync(c => c.Code == input.CategoryCode))
            ModelState.AddModelError(nameof(input.CategoryCode), L["請選類別"].Value);
        if (!ModelState.IsValid) { await FillChoices(); return View("Item", input); }

        Apply(item, input);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已儲存項目 {0}", item.Name].Value;
        return RedirectToAction(nameof(Index), new { cat = item.CategoryCode });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteItem(string id)
    {
        var item = await db.TaskItems.FindAsync(id);
        if (item is null) return NotFound();
        if (await db.Tasks.AnyAsync(t => t.ItemCode == id))
        {
            TempData["Error"] = L["{0} 已經排過工作，不能刪除；不再使用請取消「使用中」。", item.Name].Value;
            return RedirectToAction(nameof(EditItem), new { id });
        }
        db.TaskItems.Remove(item);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除項目 {0}", item.Name].Value;
        return RedirectToAction(nameof(Index), new { cat = item.CategoryCode });
    }

    /// <summary>把逗號分開的文字拆成機台類型清單（去空白、去重複）。</summary>
    public static List<string> ParseEquipTypes(string? text)
        => (text ?? "").Split([',', '，', '、'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t.Length is > 0 and <= 30)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>勾選的類型 ∪ 新增文字拆出來的類型（不分大小寫去重複，勾選的在前）。</summary>
    public static List<string> CombineEquipTypes(IEnumerable<string>? checkedTypes, string? newText)
        => (checkedTypes ?? []).Select(t => t?.Trim() ?? "").Where(t => t.Length is > 0 and <= 30)
            .Concat(ParseEquipTypes(newText))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static void Apply(TaskItem item, TaskItemInput input)
    {
        item.Name = input.Name.Trim();
        item.NameEn = string.IsNullOrWhiteSpace(input.NameEn) ? null : input.NameEn.Trim();
        item.CategoryCode = input.CategoryCode;
        item.IsActive = input.IsActive;
        var wanted = CombineEquipTypes(input.EquipTypeChoices, input.NewEquipTypes);
        item.EquipTypes.RemoveAll(t => !wanted.Contains(t.EquipType, StringComparer.OrdinalIgnoreCase));
        foreach (var t in wanted.Where(w => !item.EquipTypes.Any(e => string.Equals(e.EquipType, w, StringComparison.OrdinalIgnoreCase))))
            item.EquipTypes.Add(new TaskItemEquipType { ItemCode = item.Code, EquipType = t });
    }

    private async Task FillChoices()
    {
        var cats = await db.TaskCategories.OrderBy(c => c.Code).Select(c => new { c.Code, c.Name, c.NameEn, c.IsActive }).ToListAsync();
        var used = await db.Equipments.Where(e => e.EquipType != null).Select(e => e.EquipType!).ToListAsync();
        var fromItems = await db.TaskItemEquipTypes.Select(t => t.EquipType).ToListAsync();
        ViewBag.EquipTypes = used.Concat(fromItems).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
        ViewBag.Categories = new SelectList(
            cats.Select(c => new { c.Code, Label = LocalizedName.Of(c.Name, c.NameEn) + (c.IsActive ? "" : L["（停用）"].Value) }).ToList(), "Code", "Label");
    }
}
