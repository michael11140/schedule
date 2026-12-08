using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Localization;
using Schedule.Web.Controllers;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Areas.Admin.Controllers;

public class NewUserInput
{
    [Required(ErrorMessage = "請輸入帳號")] [StringLength(30)] [Display(Name = "帳號")]
    public string Username { get; set; } = "";
    [Required(ErrorMessage = "請輸入顯示名稱")] [StringLength(50)] [Display(Name = "顯示名稱")]
    public string DisplayName { get; set; } = "";
    [Required(ErrorMessage = "請輸入密碼")] [MinLength(8, ErrorMessage = "密碼至少 8 個字")]
    [DataType(DataType.Password)] [Display(Name = "初始密碼")]
    public string Password { get; set; } = "";
    [Compare(nameof(Password), ErrorMessage = "兩次密碼不一致")] [DataType(DataType.Password)] [Display(Name = "再輸入一次")]
    public string ConfirmPassword { get; set; } = "";
    [Range(Roles.Admin, Roles.Editor, ErrorMessage = "請選帳號等級")] [Display(Name = "等級")]
    public short Role { get; set; } = Roles.Admin;
}

/// <param name="IsSuper">目前登入的人是不是超級管理者；不是的話頁面只說明「只有超級管理者能管理帳號」。</param>
public record UsersPageModel(bool IsSuper, List<User> Users, NewUserInput Input);

/// <summary>
/// 帳號管理：只有超級管理者能新增次級管理者、重設別人的密碼。
/// 次級管理者除了這頁以外什麼都能做；改自己的密碼在 AccountController.ChangePassword。
/// </summary>
[Area("Admin"), Authorize(Policy = Roles.SuperPolicy)]
public class UsersController(AppDbContext db, IMemoryCache cache, IStringLocalizer<SharedResource> L) : Controller
{
    // 每次從資料庫查，不靠登入 Cookie 裡的資料（權限改了馬上生效）
    private Task<bool> IsSuperAsync() =>
        db.Users.AnyAsync(u => u.Username == User.Identity!.Name && u.IsActive && u.Role == Roles.Super);

    public async Task<IActionResult> Index() => View(await BuildPage(new NewUserInput()));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(NewUserInput input)
    {
        if (!await IsSuperAsync()) return Forbid();
        input.Username = input.Username.Trim();
        if (await db.Users.AnyAsync(u => u.Username.ToLower() == input.Username.ToLower()))
            ModelState.AddModelError(nameof(input.Username), L["這個帳號已經存在"].Value);
        if (!ModelState.IsValid) return View(nameof(Index), await BuildPage(input));

        var user = new User
        {
            Username = input.Username, DisplayName = input.DisplayName.Trim(),
            Role = input.Role, CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = AccountController.Hasher.HashPassword(user, input.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已新增帳號 {0}（{1}），請把初始密碼告訴他，登入後到「設定 → 改密碼」自己改掉", user.Username, user.DisplayName].Value;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>重設次級管理者的密碼（忘記密碼時）。自己的密碼請用「改密碼」；不能重設超級管理者的。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string id, string? newPassword)
    {
        if (!await IsSuperAsync()) return Forbid();
        var user = await db.Users.FindAsync(id);
        if (user is null) return NotFound();
        string? error = user.Role == Roles.Super ? L["不能重設超級管理者的密碼；自己的密碼請到「改密碼」"].Value
            : string.IsNullOrEmpty(newPassword) || newPassword.Length < 8 ? L["新密碼至少 8 個字"].Value
            : null;
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }

        user.PasswordHash = AccountController.Hasher.HashPassword(user, newPassword!);
        await db.SaveChangesAsync();
        TempData["Message"] = L["已重設 {0} 的密碼，請把新密碼告訴他，登入後自己改掉", user.Username].Value;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>改別人的等級（管理者 2 ↔ 編輯者 3）。超級管理者的等級不能改；改完 Cookie 最慢 30 秒內跟著變。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeRole(string id, short role)
    {
        if (!await IsSuperAsync()) return Forbid();
        var user = await db.Users.FindAsync(id);
        if (user is null) return NotFound();
        if (user.Role == Roles.Super || role is not (Roles.Admin or Roles.Editor))
        {
            TempData["Error"] = L["只能在管理者與編輯者之間調整，超級管理者的等級不能改"].Value;
            return RedirectToAction(nameof(Index));
        }

        user.Role = role;
        await db.SaveChangesAsync();
        PrincipalValidator.Invalidate(cache, user.Username);
        TempData["Message"] = L["已把 {0} 的等級改成{1}，他的權限最慢 30 秒內跟著變", user.Username, L[Roles.Label(role)].Value].Value;
        return RedirectToAction(nameof(Index));
    }

    private async Task<UsersPageModel> BuildPage(NewUserInput input)
    {
        var isSuper = await IsSuperAsync();
        var users = isSuper
            ? await db.Users.OrderBy(u => u.Role).ThenBy(u => u.CreatedAt).ToListAsync()
            : [];
        return new UsersPageModel(isSuper, users, input);
    }
}
