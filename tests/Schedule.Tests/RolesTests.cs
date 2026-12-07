using System.Security.Claims;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

public class RolesTests
{
    // 等級（列）× 政策（欄）：數字越小權限越大
    [Theory]
    [InlineData((short)1, Roles.SuperPolicy, true)]
    [InlineData((short)2, Roles.SuperPolicy, false)]
    [InlineData((short)3, Roles.SuperPolicy, false)]
    [InlineData((short)1, Roles.AdminPolicy, true)]
    [InlineData((short)2, Roles.AdminPolicy, true)]
    [InlineData((short)3, Roles.AdminPolicy, false)]
    [InlineData((short)1, Roles.EditorPolicy, true)]
    [InlineData((short)2, Roles.EditorPolicy, true)]
    [InlineData((short)3, Roles.EditorPolicy, true)]
    public void Allows_全部組合(short role, string policy, bool expected) =>
        Assert.Equal(expected, Roles.Allows(role, policy));

    [Theory]
    [InlineData((short)0)]
    [InlineData((short)4)]
    [InlineData((short)-1)]
    public void Allows_不認得的等級一律不通過(short role)
    {
        foreach (var p in Roles.Policies) Assert.False(Roles.Allows(role, p));
    }

    [Fact]
    public void Allows_不認得的政策不通過() => Assert.False(Roles.Allows(Roles.Super, "Nope"));

    [Fact]
    public void Policies_涵蓋三個政策() =>
        Assert.Equal([Roles.SuperPolicy, Roles.AdminPolicy, Roles.EditorPolicy], Roles.Policies);

    private static ClaimsPrincipal Principal(string? role)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "小明") };
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    [Fact]
    public void Principal_Allows_依角色宣告判斷()
    {
        Assert.True(Principal("3").Allows(Roles.EditorPolicy));
        Assert.False(Principal("3").Allows(Roles.AdminPolicy));
        Assert.True(Principal("2").Allows(Roles.AdminPolicy));
        Assert.False(Principal("2").Allows(Roles.SuperPolicy));
        Assert.True(Principal("1").Allows(Roles.SuperPolicy));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("")]
    public void Principal_沒有或壞掉的等級宣告_全部不通過(string? role)
    {
        Assert.Null(Principal(role).RoleLevel());
        foreach (var p in Roles.Policies) Assert.False(Principal(role).Allows(p));
    }
}
