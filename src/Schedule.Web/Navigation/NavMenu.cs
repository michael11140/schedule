using System.Security.Claims;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Navigation;

/// <summary>上方功能列的一個子項目。Area 為 "" 表示一般畫面。</summary>
public record NavItem(string Title, string Area, string Controller, string Action = "Index", bool NeedsLogin = false, string? Policy = null);

/// <summary>上方功能列的一個主功能；Items 超過一個時，下方會多一排子選單。</summary>
public record NavSection(string Title, NavItem[] Items)
{
    public NavItem Default => Items[0];
    public bool NeedsLogin => Items.All(i => i.NeedsLogin);
}

/// <summary>
/// 功能列的唯一定義。新增功能時只改這裡，版面會自動長出選單。
/// </summary>
public static class NavMenu
{
    public static readonly NavSection[] Sections =
    [
        new("班表",
        [
            new("月班表", "", "Schedule"),
            new("產生班表", "Admin", "Generate", NeedsLogin: true, Policy: Roles.AdminPolicy),
        ]),
        // 工作分配（首頁，原本的「今日」合併進來）：不用登入就看得到，登入才能安排工作
        new("工作分配",
        [
            new("工作分配", "", "Today"),
        ]),
        new("加班請假",
        [
            new("加班", "", "Overtime"),
            new("請假", "", "Leave"),
        ]),
        new("統計",
        [
            new("統計", "", "Stats"),
        ]),
        new("設定",
        [
            new("人員", "Admin", "Employees", NeedsLogin: true, Policy: Roles.AdminPolicy),
            new("班組與輪班", "Admin", "Crews", NeedsLogin: true, Policy: Roles.AdminPolicy),
            new("班別時段", "Admin", "Shifts", NeedsLogin: true, Policy: Roles.AdminPolicy),
            new("假別", "Admin", "LeaveTypes", NeedsLogin: true, Policy: Roles.AdminPolicy),
            new("國定假日", "Admin", "Holidays", NeedsLogin: true, Policy: Roles.AdminPolicy),
            new("產線與機台", "Admin", "Lines", NeedsLogin: true, Policy: Roles.AdminPolicy),
            new("工作項目", "Admin", "TaskItems", NeedsLogin: true, Policy: Roles.AdminPolicy),
            new("改密碼", "", "Account", "ChangePassword", NeedsLogin: true),
            new("修改歷史", "Admin", "Audit", NeedsLogin: true, Policy: Roles.AdminPolicy),
            new("帳號管理", "Admin", "Users", NeedsLogin: true, Policy: Roles.SuperPolicy),
        ]),
    ];

    /// <summary>這個人看得到哪些子項目：沒登入的人看全部（帶鎖頭，點了會要求登入）；登入後隱藏等級不夠的。</summary>
    public static NavItem[] VisibleItems(NavSection section, ClaimsPrincipal user)
    {
        var loggedIn = user.Identity?.IsAuthenticated == true;
        return section.Items.Where(i => !loggedIn || i.Policy is null || user.Allows(i.Policy)).ToArray();
    }

    /// <summary>目前畫面屬於哪個主功能、哪個子項目。</summary>
    public static (NavSection? Section, NavItem? Item) Find(string? area, string? controller, string? action)
    {
        area ??= "";
        // 工作的新增、修改頁（TasksController）屬於「工作分配」
        if (area == "" && Same("Tasks", controller)) (controller, action) = ("Today", "Index");
        foreach (var s in Sections)
        {
            // 先找 controller + action 都相同的，再找只有 controller 相同的（例如人員的新增、編輯頁）
            var exact = s.Items.FirstOrDefault(i => Same(i.Area, area) && Same(i.Controller, controller) && Same(i.Action, action));
            if (exact is not null) return (s, exact);
        }
        foreach (var s in Sections)
        {
            var byController = s.Items.FirstOrDefault(i => Same(i.Area, area) && Same(i.Controller, controller)
                && s.Items.Count(x => Same(x.Controller, controller)) == 1);
            if (byController is not null) return (s, byController);
        }
        return (null, null);
    }

    private static bool Same(string a, string? b) => string.Equals(a, b ?? "", StringComparison.OrdinalIgnoreCase);
}
