using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Controllers;

public class LoginInput
{
    [Required(ErrorMessage = "請輸入帳號")] [Display(Name = "帳號")]
    public string Username { get; set; } = "";
    [Required(ErrorMessage = "請輸入密碼")] [DataType(DataType.Password)] [Display(Name = "密碼")]
    public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
}

public class SetupInput
{
    [Required(ErrorMessage = "請輸入帳號")] [StringLength(30)] [Display(Name = "帳號")]
    public string Username { get; set; } = "";
    [Required(ErrorMessage = "請輸入顯示名稱")] [StringLength(50)] [Display(Name = "顯示名稱")]
    public string DisplayName { get; set; } = "";
    [Required(ErrorMessage = "請輸入密碼")] [MinLength(8, ErrorMessage = "密碼至少 8 個字")]
    [DataType(DataType.Password)] [Display(Name = "密碼")]
    public string Password { get; set; } = "";
    [Compare(nameof(Password), ErrorMessage = "兩次密碼不一致")] [DataType(DataType.Password)] [Display(Name = "再輸入一次")]
    public string ConfirmPassword { get; set; } = "";
}

public class AccountController(AppDbContext db) : Controller
{
    private static readonly PasswordHasher<User> Hasher = new();

    [HttpGet]
    public async Task<IActionResult> Login(string? returnUrl)
    {
        if (!await db.Users.AnyAsync()) return RedirectToAction(nameof(Setup));
        return View(new LoginInput { ReturnUrl = returnUrl });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (!ModelState.IsValid) return View(input);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == input.Username && u.IsActive);
        if (user is null || Hasher.VerifyHashedPassword(user, user.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError("", "帳號或密碼錯誤");
            return View(input);
        }

        user.LastLoginAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await SignInAsync(user);

        return Url.IsLocalUrl(input.ReturnUrl)
            ? LocalRedirect(input.ReturnUrl!)
            : RedirectToAction("Index", "Today");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Today");
    }

    /// <summary>系統第一次啟動、還沒有任何帳號時，建立第一組管理員。</summary>
    [HttpGet]
    public async Task<IActionResult> Setup()
    {
        if (await db.Users.AnyAsync()) return RedirectToAction(nameof(Login));
        return View(new SetupInput());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Setup(SetupInput input)
    {
        if (await db.Users.AnyAsync()) return RedirectToAction(nameof(Login));
        if (!ModelState.IsValid) return View(input);

        var user = new User
        {
            Username = input.Username.Trim(),
            DisplayName = input.DisplayName.Trim(),
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = Hasher.HashPassword(user, input.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        await SignInAsync(user);

        TempData["Message"] = "管理員帳號已建立";
        return RedirectToAction("Index", "Employees", new { area = "Admin" });
    }

    private Task SignInAsync(User user)
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, user.Username), new Claim("display_name", user.DisplayName)],
            CookieAuthenticationDefaults.AuthenticationScheme);
        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }
}
