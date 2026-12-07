using System.Security.Claims;
using Microsoft.Extensions.Caching.Memory;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests.Db;

public class PrincipalValidatorDbTests : DbTest
{
    private static ClaimsPrincipal Principal(string name, string? role)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, name) };
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private async Task<string> AddUserAsync(short role, bool active = true)
    {
        var name = "t" + Rnd.ToLowerInvariant();
        await using var db = CreateContext();
        db.Users.Add(new User
        {
            Username = name, PasswordHash = "x", DisplayName = "測試帳號",
            Role = role, IsActive = active, CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return name;
    }

    private PrincipalValidator NewValidator(IMemoryCache? cache = null) =>
        new(CreateContext(), cache ?? new MemoryCache(new MemoryCacheOptions()));

    [DbFact]
    public async Task 等級相符且啟用_通過()
    {
        var name = await AddUserAsync(Roles.Editor);
        Assert.True(await NewValidator().IsValidAsync(Principal(name, "3")));
    }

    [DbFact]
    public async Task 降級後_拒絕()
    {
        var name = await AddUserAsync(Roles.Admin);
        Assert.True(await NewValidator().IsValidAsync(Principal(name, "2")));

        await using (var db = CreateContext())
        {
            (await db.Users.FindAsync(name))!.Role = Roles.Editor;
            await db.SaveChangesAsync();
        }
        // 新的快取（＝過了 30 秒）：Cookie 還寫著 2，資料庫已經是 3
        Assert.False(await NewValidator().IsValidAsync(Principal(name, "2")));
    }

    [DbFact]
    public async Task 停用後_拒絕()
    {
        var name = await AddUserAsync(Roles.Admin);
        await using (var db = CreateContext())
        {
            (await db.Users.FindAsync(name))!.IsActive = false;
            await db.SaveChangesAsync();
        }
        Assert.False(await NewValidator().IsValidAsync(Principal(name, "2")));
    }

    [DbFact]
    public async Task 查詢快取30秒_Invalidate後立刻重查()
    {
        var name = await AddUserAsync(Roles.Admin);
        var cache = new MemoryCache(new MemoryCacheOptions());
        Assert.True(await NewValidator(cache).IsValidAsync(Principal(name, "2")));

        await using (var db = CreateContext())
        {
            (await db.Users.FindAsync(name))!.Role = Roles.Editor;
            await db.SaveChangesAsync();
        }
        // 快取還在：這 30 秒內仍視為有效（降級最慢 30 秒生效）
        Assert.True(await NewValidator(cache).IsValidAsync(Principal(name, "2")));

        PrincipalValidator.Invalidate(cache, name);
        Assert.False(await NewValidator(cache).IsValidAsync(Principal(name, "2")));
    }

    [DbFact]
    public async Task 沒有等級宣告_或帳號不存在_拒絕()
    {
        var name = await AddUserAsync(Roles.Super);
        Assert.False(await NewValidator().IsValidAsync(Principal(name, null)));
        Assert.False(await NewValidator().IsValidAsync(Principal("nobody" + Rnd, "1")));
    }
}
