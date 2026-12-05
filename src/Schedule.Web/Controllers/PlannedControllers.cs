using Microsoft.AspNetCore.Mvc;

namespace Schedule.Web.Controllers;

// 之後才會做的功能，目前只顯示「開發中」與預計內容。

public class StatsController : Controller
{
    public IActionResult Index() => View("ComingSoon", new ComingSoonModel("統計",
        "每月加班時數統計。",
        "固定加班＋加班紀錄合計",
        "超過每月 46 小時會標示提醒",
        "可以匯出 Excel"));
}
