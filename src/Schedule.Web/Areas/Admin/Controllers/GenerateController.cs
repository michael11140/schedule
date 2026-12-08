using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Schedule.Web.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Services;

namespace Schedule.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class GenerateController(AppDbContext db, ScheduleGenerator generator, TimeProvider clock, IStringLocalizer<SharedResource> L) : Controller
{
    public async Task<IActionResult> Index()
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        ViewBag.Today = today;
        ViewBag.LastDate = await db.Attendances.MaxAsync(a => (DateOnly?)a.WorkDate);
        ViewBag.EmployeeCount = await db.Employees.CountAsync(e => e.IsActive);
        ViewBag.NoPeriodCount = await db.Employees.CountAsync(e => e.IsActive && !e.CrewPeriods.Any());
        return View(new DateOnly(today.Year, today.Month, 1));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Run(string month)
    {
        if (!DateOnly.TryParse(month + "-01", out var start))
        {
            TempData["Error"] = L["月份格式不正確"].Value;
            return RedirectToAction(nameof(Index));
        }
        var s = await generator.GenerateMonthsAsync(start, months: 2);
        TempData["Message"] =
            L["已產生 {0} ～ {1} 的班表：新增 {2}、更新 {3}、刪除 {4} 天。", DateText.Date(s.From), DateText.Date(s.To), s.Inserted, s.Updated, s.Deleted].Value;
        return RedirectToAction("Index", "Schedule", new { area = "", year = start.Year, month = start.Month });
    }
}
