using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Localization;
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
}

/// <param name="OffShifts">國定假日放假的班別名稱；其他班別國定假日照常上班、當天超過 8 小時的部分算加班。</param>
public record HolidayPageModel(int Year, List<Holiday> Holidays, HolidayInput Input, List<string> OffShifts);

/// <summary>
/// 設定 › 國定假日：一年一張清單，新增、刪除。
/// 國定假日是絕對的：那天上不上班由班別的「國定假日要出勤」決定；新增、刪除後那天已產生的班表馬上重算（今天以前也算，手動改過的不動）。
/// </summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class HolidaysController(AppDbContext db, ScheduleGenerator generator, TimeProvider clock, IStringLocalizer<SharedResource> L) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<IActionResult> Index(int? year)
        => View(await Page(year ?? Today.Year, new HolidayInput()));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(HolidayInput input)
    {
        input.Name = input.Name?.Trim() ?? "";
        if (input.Date is { } d && await db.Holidays.AnyAsync(h => h.HolidayDate == d))
            ModelState.AddModelError(nameof(input.Date), L["{0} 已經設定過了；要改請先刪掉", DateText.Date(d)].Value);
        if (!ModelState.IsValid)
            return View(nameof(Index), await Page(input.Date?.Year ?? Today.Year, input));

        var date = input.Date!.Value;
        db.Holidays.Add(new Holiday { HolidayDate = date, Name = input.Name });
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增 {0} {1}", DateText.Date(date), input.Name].Value + await Regenerate(date);
        return RedirectToAction(nameof(Index), new { year = date.Year });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(DateOnly id)
    {
        var h = await db.Holidays.FindAsync(id);
        if (h is null) return NotFound();
        db.Holidays.Remove(h);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已刪除 {0} {1}", DateText.Date(id), h.Name].Value + await Regenerate(id);
        return RedirectToAction(nameof(Index), new { year = id.Year });
    }

    private async Task<HolidayPageModel> Page(int year, HolidayInput input)
    {
        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, 12, 31);
        var list = await db.Holidays.Where(h => h.HolidayDate >= from && h.HolidayDate <= to)
            .OrderBy(h => h.HolidayDate).ToListAsync();
        var off = await db.ShiftTypes.Where(s => s.IsActive && !s.WorksOnHolidays)
            .OrderBy(s => s.AttendStart).Select(s => new { s.Name, s.NameEn }).ToListAsync();
        return new HolidayPageModel(year, list, input, off.Select(s => LocalizedName.Of(s.Name, s.NameEn)).ToList());
    }

    private async Task<string> Regenerate(DateOnly date)
    {
        var changed = await generator.RegenerateDaysAsync([date]);
        return changed == 0 ? "" : L["；已重算那天的班表（{0} 人有變動，手動改過的不動）", changed].Value;
    }
}
