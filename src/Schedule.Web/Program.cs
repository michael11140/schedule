using System.Globalization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Schedule.Web;
using Schedule.Web.Data;
using Schedule.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// 連線字串不含密碼（appsettings.json）；密碼另外放在 Database:Password（User Secrets 或環境變數 Database__Password）
var csb = new Npgsql.NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("缺少連線字串 ConnectionStrings:Default，請見 README"));
var dbPassword = builder.Configuration["Database:Password"];
if (!string.IsNullOrEmpty(dbPassword)) csb.Password = dbPassword;
var connectionString = csb.ConnectionString;

builder.Services.AddDbContext<AppDbContext>(o => o
    .UseNpgsql(connectionString)
    .UseSnakeCaseNamingConvention());

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IAuditScope, AuditScope>();
builder.Services.AddScoped<ScheduleGenerator>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/Login";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
    });
builder.Services.AddAuthorization();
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
