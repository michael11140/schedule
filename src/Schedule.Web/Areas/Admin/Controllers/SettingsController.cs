using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Areas.Admin.Controllers;

/// <summary>
/// 舊網址轉址。設定的各項目各有自己的 Controller：
/// 人員 EmployeesController、班組 CrewsController、班別 ShiftsController、假別 LeaveTypesController、
/// 國定假日 HolidaysController、工作項目 TaskItemsController、產線與機台 LinesController；改密碼在 AccountController、帳號管理在 UsersController。
/// </summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class SettingsController : Controller
{
    public IActionResult Index() => RedirectToAction("Index", "Employees");

    /// <summary>舊網址：國定假日已經有自己的頁面。</summary>
    public IActionResult Holidays() => RedirectToAction("Index", "Holidays");

    /// <summary>舊網址：原本的「管理員帳號」（開發中），轉到帳號管理。</summary>
    public IActionResult Users() => RedirectToAction("Index", "Users");
}
