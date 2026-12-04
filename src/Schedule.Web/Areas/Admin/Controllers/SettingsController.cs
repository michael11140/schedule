using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Schedule.Web.Controllers;

namespace Schedule.Web.Areas.Admin.Controllers;

/// <summary>設定裡還沒做好的項目（人員已完成，在 EmployeesController）。</summary>
[Area("Admin"), Authorize]
public class SettingsController : Controller
{
    public IActionResult Index() => RedirectToAction("Index", "Employees");

    public IActionResult Crews() => Soon("班組與輪班",
        "設定班組和輪班規則。",
        "做幾天休幾天，或固定星期幾上班",
        "起算日：哪一天是這個班組循環的第一天",
        "週休型的班組是否跟著國定假日放假");

    public IActionResult Shifts() => Soon("班別時段",
        "設定日班、夜班等時段。",
        "上下班時間、正常工時、固定加班時段、休息時間");

    public IActionResult Holidays() => Soon("國定假日",
        "維護國定假日與補班日，只影響週休型的班組。");

    public IActionResult Lines() => Soon("產線與機台",
        "維護產線，以及每條產線底下的機台與機台類型（例如洗車機）。");

    public IActionResult TaskItems() => Soon("工作項目",
        "維護工作類別與工作項目，並設定每個工作項目能用在哪些機台類型。");

    public IActionResult Users() => Soon("管理員帳號",
        "新增、停用管理員帳號，以及修改密碼。");

    private ViewResult Soon(string title, string desc, params string[] points)
        => View("~/Views/Shared/ComingSoon.cshtml", new ComingSoonModel(title, desc, points));
}
