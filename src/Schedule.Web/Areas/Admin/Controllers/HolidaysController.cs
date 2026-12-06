using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Areas.Admin.Controllers;

public class HolidayInput
{
    [Required(ErrorMessage = "請選日期")] [Display(Name = "日期")]
    public DateOnly? Date { get; set; }

    [Required(ErrorMessage = "請輸入名稱")] [StringLength(50)] [Display(Name = "名稱")]
    public string Name { get; set; } = "";

    [Display(Name = "種類")]
    public string Kind { get; set; } = Codes.HolidayKind.Holiday;
}

public record HolidayPageModel(int Year, List<Holiday> Holidays, HolidayInput Input, List<string> FollowingCrews);

/// <summary>
/// 設定 › 國定假日：一年一張清單，新增、刪除。
/// 只影響「照星期排＋跟國定假日」的班組；改了今天以後的日子，那天的班表會自動重算。
/// </summary>
[Area("Admin"), Authorize]
public class HolidaysController(AppDbContext db, ScheduleGenerator generator, TimeProvider clock) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<IActionResult> Index(int? year)
        => View(await Page(year ?? Today.Year, new HolidayInput()));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(HolidayInput input)
    {
        input.Name = input.Name?.Trim() ?? "";
        if (input.Kind != Codes.HolidayKind.Holiday && input.Kind != Codes.HolidayKind.Makeup)
            ModelState.AddModelError(nameof(input.Kind), "請選放假或補班");
        if (input.Date is { } d && await db.Holidays.AnyAsync(h => h.HolidayDate == d))
            ModelState.AddModelError(nameof(input.Date), $"{d:yyyy'/'MM'/'dd} 已經設定過了；要改請先刪掉");
        if (!ModelState.IsValid)
            return View(nameof(Index), await Page(input.Date?.Year ?? Today.Year, input));

        var date = input.Date!.Value;
        db.Holidays.Add(new Holiday { HolidayDate = date, Name = input.Name, Kind = input.Kind });
        await db.SaveChangesAsync();
        TempData["Message"] = $"已新增 {date:yyyy'/'MM'/'dd} {input.Name}" + await Regenerate(date);
        return RedirectToAction(nameof(Index), new { year = date.Year });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(DateOnly id)
    {
        var h = await db.Holidays.FindAsync(id);
        if (h is null) return NotFound();
        db.Holidays.Remove(h);
        await db.SaveChangesAsync();
        TempData["Message"] = $"已刪除 {id:yyyy'/'MM'/'dd} {h.Name}" + await Regenerate(id);
        return RedirectToAction(nameof(Index), new { year = id.Year });
    }

    private async Task<HolidayPageModel> Page(int year, HolidayInput input)
    {
        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, 12, 31);
        var list = await db.Holidays.Where(h => h.HolidayDate >= from && h.HolidayDate <= to)
            .OrderBy(h => h.HolidayDate).ToListAsync();
        var crews = await db.Crews.Where(c => c.IsActive && c.RuleType == Codes.RuleType.Weekly && c.FollowsHolidays)
            .OrderBy(c => c.Code).Select(c => c.Name).ToListAsync();
        return new HolidayPageModel(year, list, input, crews);
    }

    /// <summary>那天已經產生過班表、而且是今天以後，就重算那一天（手動改過的不動）。</summary>
    private async Task<string> Regenerate(DateOnly date)
    {
        if (date < Today) return "；今天以前的班表不會改";
        if (!await db.Attendances.AnyAsync(a => a.WorkDate == date)) return "";
        var s = await generator.GenerateAsync(date, date);
        return s.Updated + s.Inserted + s.Deleted == 0 ? "；那天的班表不受影響"
            : $"；已重算那天的班表（{s.Updated + s.Inserted + s.Deleted} 人有變動）";
    }
}
