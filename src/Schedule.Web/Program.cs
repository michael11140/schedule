using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Schedule.Web;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

// 以 Windows 服務執行時，工作目錄是 System32，所以 ContentRoot 要指定成程式所在資料夾（見 docs/DEPLOY.md）
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : default
});
// 不是以服務執行（開發、dotnet run）時不會有任何作用
builder.Host.UseWindowsService(o => o.ServiceName = "ScheduleWeb");

// 連線字串不含密碼（appsettings.json）；密碼另外放在 Database:Password（User Secrets 或環境變數 Database__Password）
var csb = new Npgsql.NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("缺少連線字串 ConnectionStrings:Default，請見 README")); // i18n-skip：啟動時給開發者看的訊息
var dbPassword = builder.Configuration["Database:Password"];
if (!string.IsNullOrEmpty(dbPassword)) csb.Password = dbPassword;
var connectionString = csb.ConnectionString;

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuditScope>(sp =>
{
    var accessor = sp.GetRequiredService<IHttpContextAccessor>();
    return new AuditScope(() => accessor.HttpContext?.User.Identity?.Name);
});
builder.Services.AddScoped<AuditInterceptor>();
builder.Services.AddDbContext<AppDbContext>((sp, o) => o
    .UseNpgsql(connectionString)
    .UseSnakeCaseNamingConvention()
    .AddInterceptors(sp.GetRequiredService<AuditInterceptor>()));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ScheduleGenerator>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/Denied";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        // 每個請求核對帳號：等級被改、停用、沒有等級的舊 Cookie 都會被拒絕並登出（查詢快取 30 秒）
        o.Events.OnValidatePrincipal = async ctx =>
        {
            var validator = ctx.HttpContext.RequestServices.GetRequiredService<PrincipalValidator>();
            if (ctx.Principal is null || !await validator.IsValidAsync(ctx.Principal))
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });
builder.Services.AddMemoryCache();
builder.Services.AddScoped<PrincipalValidator>();
builder.Services.AddAuthorization(o =>
{
    // 政策只有一個判斷來源：Roles.Allows
    foreach (var policy in Roles.Policies)
        o.AddPolicy(policy, p => p.RequireAuthenticatedUser().RequireAssertion(ctx => ctx.User.Allows(policy)));
});
builder.Services.AddLocalization(o => o.ResourcesPath = "Resources");
builder.Services.AddControllersWithViews()
    .AddViewLocalization()
    .AddDataAnnotationsLocalization(o => o.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SharedResource)));

var app = builder.Build();

// 語言只看 cookie（.AspNetCore.Culture）；不看瀏覽器的 Accept-Language，沒設定一律中文。
var zhTw = new CultureInfo("zh-TW");
var cultures = new[] { zhTw, new CultureInfo("en") };
var localization = new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(zhTw),
    SupportedCultures = cultures,
    SupportedUICultures = cultures
};
localization.RequestCultureProviders.Clear();
localization.RequestCultureProviders.Add(new CookieRequestCultureProvider());
app.UseRequestLocalization(localization);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Today}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
