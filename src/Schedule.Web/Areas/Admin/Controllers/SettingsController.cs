using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Schedule.Web.Controllers;

namespace Schedule.Web.Areas.Admin.Controllers;

/// <summary>
/// 設定裡還沒做好的項目。已完成的各有自己的 Controller：
/// 人員 EmployeesController、班組 CrewsController、班別 ShiftsController、工作項目 TaskItemsController。
/// </summary>
[Area("Admin"), Authorize]
public class SettingsController : Controller
{
    public IActionResult Index() => RedirectToAction("Index", "Employees");

    public IActionResult Holidays() => Soon("國定假日",
        "維護國定假日與補班日，只影響照星期排的班組。");

    public IActionResult Lines() => Soon("產線與機台",
        "維護產線，以及每條產線底下的機台與機台類型。");

    public IActionResult Users() => Soon("管理員帳號",
        "新增、停用管理員帳號，以及修改密碼。");

    private ViewResult Soon(string title, string desc, params string[] points)
        => View("~/Views/Shared/ComingSoon.cshtml", new ComingSoonModel(title, desc, points));
}
