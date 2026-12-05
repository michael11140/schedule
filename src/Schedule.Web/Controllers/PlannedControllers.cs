using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Schedule.Web.Controllers;

// 第二階段的功能，目前只顯示「開發中」與預計內容。

[Authorize]
public class TasksController : Controller
{
    public IActionResult Index() => View("ComingSoon", new ComingSoonModel("工作分配",
        "選一天，把工作派給當天上班的人。",
        "先選產線，再選該產線的機台，工作項目只列出這台機台類型能做的",
        "每筆工作有開始、結束時間，可以指派多人",
        "派好的工作會顯示在「今日」"));
}

[Authorize]
public class AbsenceController : Controller
{
    public IActionResult Index() => View("ComingSoon", new ComingSoonModel("請假",
        "登記與查詢請假。",
        "可以只請某天的幾個小時，也可以請一段日期",
        "月班表格子依請假時段塗上假別顏色，下面寫「-時數」",
        "每種假別有自己的顏色"));
}

public class StatsController : Controller
{
    public IActionResult Index() => View("ComingSoon", new ComingSoonModel("統計",
        "每月加班時數統計。",
        "固定加班＋加班紀錄合計",
        "超過每月 46 小時會標示提醒",
        "可以匯出 Excel"));
}
