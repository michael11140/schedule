using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Schedule.Web.Controllers;

namespace Schedule.Web.Areas.Admin.Controllers;

/// <summary>
/// 設定裡還沒做好的項目。已完成的各有自己的 Controller：
/// 人員 EmployeesController、班組 CrewsController、班別 ShiftsController、假別 LeaveTypesController、
/// 國定假日 HolidaysController、工作項目 TaskItemsController、產線與機台 LinesController。
/// </summary>
[Area("Admin"), Authorize]
public class SettingsController : Controller
{
    public IActionResult Index() => RedirectToAction("Index", "Employees");

    /// <summary>舊網址：國定假日已經有自己的頁面。</summary>
    public IActionResult Holidays() => RedirectToAction("Index", "Holidays");

    public IActionResult Users() => Soon("管理員帳號",
        "新增、停用管理員帳號，以及修改密碼。");

    private ViewResult Soon(string title, string desc, params string[] points)
        => View("~/Views/Shared/ComingSoon.cshtml", new ComingSoonModel(title, desc, points));
}
