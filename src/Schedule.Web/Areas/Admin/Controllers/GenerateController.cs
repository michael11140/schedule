using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Schedule.Web.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Services;

namespace Schedule.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class GenerateController(AppDbContext db, ScheduleGenerator generator, TimeProvider clock) : Controller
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
            TempData["Error"] = "月份格式不正確";
            return RedirectToAction(nameof(Index));
        }
        var s = await generator.GenerateMonthsAsync(start, months: 2);
        TempData["Message"] =
            $"已產生 {s.From:yyyy'/'MM'/'dd} ～ {s.To:yyyy'/'MM'/'dd} 的班表：新增 {s.Inserted}、更新 {s.Updated}、刪除 {s.Deleted} 天。";
        return RedirectToAction("Index", "Schedule", new { area = "", year = start.Year, month = start.Month });
    }
}
