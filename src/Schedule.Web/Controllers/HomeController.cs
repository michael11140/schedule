using System.Diagnostics;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Schedule.Web.Models;
using Schedule.Web.Services;

namespace Schedule.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => RedirectToAction("Index", "Today");

    /// <summary>切換語言：寫 cookie 後回原頁。returnUrl 只接受站內網址；不支援的語言當作中文。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult SetLanguage(string? culture, string? returnUrl)
    {
        var c = LocalUrl.NormalizeCulture(culture) ?? "zh-TW";
        Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(c)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, SameSite = SameSiteMode.Lax, HttpOnly = true });
        return LocalRedirect(LocalUrl.Safe(returnUrl));
    }

    /// <summary>驗證多語言用（只有開發環境）：cookie 設 en 顯示英文，zh-TW 顯示中文。</summary>
    public IActionResult I18nCheck([FromServices] IStringLocalizer<SharedResource> L, [FromServices] IHostEnvironment env)
        => env.IsDevelopment() ? Content(L["多語言測試"].Value) : NotFound();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
        => View("~/Views/Shared/Error.cshtml", new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
