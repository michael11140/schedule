using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Areas.Admin.Controllers;

/// <summary>班組的一段：上班或休息幾天。</summary>
public class SegmentInput
{
    public string Kind { get; set; } = Codes.SegmentKind.Work;
    public short Days { get; set; } = 1;
}

public class CrewInput
{
    public bool IsNew { get; set; }

    [Required(ErrorMessage = "請輸入代碼")] [StringLength(20)] [Display(Name = "代碼")]
    [RegularExpression(SettingsRules.CodePattern, ErrorMessage = SettingsRules.CodeMessage)]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "請輸入名稱")] [StringLength(50)] [Display(Name = "名稱")]
    public string Name { get; set; } = "";

    [Display(Name = "規則")]
    public string RuleType { get; set; } = Codes.RuleType.Cycle;

    [Display(Name = "起算日")]
    public DateOnly? AnchorDate { get; set; }

    [Display(Name = "使用中")]
    public bool IsActive { get; set; } = true;

    public List<SegmentInput> Segments { get; set; } = [];
}

/// <summary>設定代碼的共用規則。</summary>
public static class SettingsRules
{
    public const string CodePattern = @"^[A-Za-z0-9_\-]+$";
    public const string CodeMessage = "代碼只能用英文字母、數字、- 或 _"; // i18n-skip：DataAnnotations 以這段文字當 key 翻譯，en.resx 有對應
}

/// <summary>設定 › 班組與輪班。</summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class CrewsController(AppDbContext db, ScheduleGenerator generator, TimeProvider clock, IStringLocalizer<SharedResource> L) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<IActionResult> Index()
    {
        var crews = await db.Crews.Include(c => c.Segments).OrderBy(c => c.Code).ToListAsync();
        var today = Today;
        ViewBag.Members = await db.EmployeeCrews
            .Where(p => p.StartDate <= today && (p.EndDate == null || p.EndDate >= today) && p.Employee!.IsActive)
            .GroupBy(p => p.CrewCode)
            .ToDictionaryAsync(g => g.Key, g => g.Count());
        return View(crews);
    }

    [HttpGet]
    public IActionResult Create() => View("Edit", new CrewInput
    {
        IsNew = true,
        AnchorDate = Today,
        Segments = [new() { Kind = Codes.SegmentKind.Work, Days = 4 }, new() { Kind = Codes.SegmentKind.Off, Days = 2 }]
    });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CrewInput input)
    {
        input.IsNew = true;
        input.Code = input.Code.Trim();
        if (await db.Crews.AnyAsync(c => c.Code == input.Code))
            ModelState.AddModelError(nameof(input.Code), L["這個代碼已經存在"].Value);
        Validate(input);
        if (!ModelState.IsValid) return View("Edit", input);

        var crew = new Crew { Code = input.Code };
        Apply(crew, input);
        crew.Segments = ToSegments(input);
        db.Crews.Add(crew);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增 {0}", crew.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var c = await db.Crews.Include(x => x.Segments).FirstOrDefaultAsync(x => x.Code == id);
        if (c is null) return NotFound();
        return View(new CrewInput
        {
            Code = c.Code, Name = c.Name, RuleType = c.RuleType, AnchorDate = c.AnchorDate,
            IsActive = c.IsActive,
            Segments = c.Segments.OrderBy(s => s.Seq).Select(s => new SegmentInput { Kind = s.Kind, Days = s.Days }).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, CrewInput input)
    {
        var crew = await db.Crews.Include(x => x.Segments).FirstOrDefaultAsync(x => x.Code == id);
        if (crew is null) return NotFound();
        input.Code = id;
        ModelState.Remove(nameof(input.Code));
        Validate(input);
        if (!ModelState.IsValid) return View(input);

        var before = RuleText(crew);
        await using var tx = await db.Database.BeginTransactionAsync();
        Apply(crew, input);
        db.CrewSegments.RemoveRange(crew.Segments);
        await db.SaveChangesAsync();
        db.CrewSegments.AddRange(ToSegments(input).Select(s => { s.CrewCode = id; return s; }));
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var msg = L["已儲存 {0}", crew.Name].Value;
        db.ChangeTracker.Clear();
        var after = RuleText(await db.Crews.Include(x => x.Segments).FirstAsync(x => x.Code == id));
        if (before != after) msg += await RegenerateFuture();
        TempData["Message"] = msg;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>沒有人用過才可以刪除；用過的只能停用，舊班表才看得懂。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var crew = await db.Crews.FindAsync(id);
        if (crew is null) return NotFound();
        if (await db.EmployeeCrews.AnyAsync(p => p.CrewCode == id) || await db.Attendances.AnyAsync(a => a.CrewCode == id))
        {
            TempData["Error"] = L["{0} 已經有人員或班表使用，不能刪除；不再使用請取消「使用中」。", crew.Name].Value;
            return RedirectToAction(nameof(Edit), new { id });
        }
        db.Crews.Remove(crew);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除 {0}", crew.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    private void Validate(CrewInput input)
    {
        foreach (var p in CrewRules.Validate(L, input.RuleType, input.Segments.Select(s => (s.Kind, (int)s.Days)).ToList(), input.AnchorDate))
            ModelState.AddModelError(p.Field, p.Message);
    }

    private static void Apply(Crew crew, CrewInput input)
    {
        crew.Name = input.Name.Trim();
        crew.RuleType = input.RuleType;
        crew.AnchorDate = input.RuleType == Codes.RuleType.Cycle ? input.AnchorDate : null;
        crew.IsActive = input.IsActive;
    }

    private static List<CrewSegment> ToSegments(CrewInput input)
        => input.Segments.Select((s, i) => new CrewSegment { Seq = (short)(i + 1), Kind = s.Kind, Days = s.Days }).ToList();

    /// <summary>排法的文字摘要，用來判斷規則有沒有變（名稱、使用中改了不用重算）。</summary>
    private static string RuleText(Crew c)
        => $"{c.RuleType}|{c.AnchorDate}|" + string.Join(",", c.Segments.OrderBy(s => s.Seq).Select(s => $"{s.Kind}{s.Days}"));

    /// <summary>規則改了：已產生的班表從今天起重算（過去和手動改過的不動）。</summary>
    private async Task<string> RegenerateFuture()
    {
        var last = await db.Attendances.MaxAsync(a => (DateOnly?)a.WorkDate);
        if (last is null || last < Today) return "";
        var s = await generator.GenerateAsync(Today, last.Value);
        return L["；規則有變，已從今天起重算班表（新增 {0}、更新 {1}、刪除 {2} 天）", s.Inserted, s.Updated, s.Deleted].Value;
    }
}
