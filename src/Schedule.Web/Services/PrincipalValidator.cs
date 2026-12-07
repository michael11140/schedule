using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>登入者身分（Claim）的小工具。</summary>
public static class PrincipalExtensions
{
    /// <summary>登入時寫進 <see cref="ClaimTypes.Role"/> 的帳號等級；沒登入或沒有等級回 null。</summary>
    public static short? RoleLevel(this ClaimsPrincipal user) =>
        short.TryParse(user.FindFirstValue(ClaimTypes.Role), out var r) ? r : null;

    /// <summary>目前的人能不能通過這個政策（選單、畫面按鈕用；實際把關還是 <c>[Authorize(Policy)]</c>）。</summary>
    public static bool Allows(this ClaimsPrincipal user, string policy) =>
        user.RoleLevel() is { } r && Roles.Allows(r, policy);
}

/// <summary>
/// 每個請求檢查登入 Cookie 還有沒有效：帳號要還在、啟用中，而且等級跟 Cookie 裡記的一樣。
/// 查資料庫的結果快取 30 秒，所以降級、停用最慢 30 秒內生效。
/// </summary>
public class PrincipalValidator(AppDbContext db, IMemoryCache cache)
{
    public static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(30);

    private sealed record Snapshot(short Role, bool IsActive);

    /// <summary>true＝Cookie 仍有效；false＝要拒絕並登出（沒有等級、帳號不見、停用、等級被改過）。</summary>
    public async Task<bool> IsValidAsync(ClaimsPrincipal principal)
    {
        var name = principal.Identity?.Name;
        if (string.IsNullOrEmpty(name) || principal.RoleLevel() is not { } claimRole) return false;

        var snap = await cache.GetOrCreateAsync(Key(name), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = CacheTime;
            return await db.Users.AsNoTracking().Where(u => u.Username == name)
                .Select(u => new Snapshot(u.Role, u.IsActive)).FirstOrDefaultAsync();
        });
        return snap is { IsActive: true } && snap.Role == claimRole;
    }

    /// <summary>帳號資料剛改過（等級、停用）時呼叫，讓這台伺服器立刻重查，不用等 30 秒。</summary>
    public static void Invalidate(IMemoryCache cache, string username) => cache.Remove(Key(username));

    private static string Key(string username) => "auth-user:" + username;
}
