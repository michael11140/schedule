using System.Globalization;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

public class LocalizedNameTests
{
    static readonly CultureInfo Zh = new("zh-TW");
    static readonly CultureInfo En = new("en");

    [Fact]
    public void 中文介面一律用中文名稱() => Assert.Equal("日班", LocalizedName.Of("日班", "Day shift", Zh));

    [Fact]
    public void 英文介面有英文名稱就用英文() => Assert.Equal("Day shift", LocalizedName.Of("日班", "Day shift", En));

    [Fact]
    public void 英文介面沒有英文名稱用中文()
    {
        Assert.Equal("日班", LocalizedName.Of("日班", null, En));
        Assert.Equal("日班", LocalizedName.Of("日班", "", En));
        Assert.Equal("日班", LocalizedName.Of("日班", "   ", En));
    }

    [Fact]
    public void 英文名稱前後空白會去掉() => Assert.Equal("Day shift", LocalizedName.Of("日班", " Day shift ", En));

    [Fact]
    public void 英文的地區變體也算英文() => Assert.Equal("Day shift", LocalizedName.Of("日班", "Day shift", new CultureInfo("en-US")));

    [Fact]
    public void 依目前介面語言判斷()
    {
        var old = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = En;
            Assert.Equal("Line 1", LocalizedName.Of("第一線", "Line 1"));
            CultureInfo.CurrentUICulture = Zh;
            Assert.Equal("第一線", LocalizedName.Of("第一線", "Line 1"));
        }
        finally { CultureInfo.CurrentUICulture = old; }
    }

    [Fact]
    public void 主檔物件_依介面語言取名稱_找不到用代碼()
    {
        var old = CultureInfo.CurrentUICulture;
        try
        {
            var shift = new ShiftType { Code = "DAY", Name = "日班", NameEn = "Day shift" };
            var leave = new LeaveType { Code = "SICK", Name = "病假" };
            CultureInfo.CurrentUICulture = En;
            Assert.Equal("Day shift", LocalizedName.Of(shift));
            Assert.Equal("病假", LocalizedName.Of(leave));
            Assert.Equal("Day shift", LocalizedName.Of(shift, "DAY"));
            Assert.Equal("X", LocalizedName.Of((LeaveType?)null, "X"));
            CultureInfo.CurrentUICulture = Zh;
            Assert.Equal("日班", LocalizedName.Of(shift));
        }
        finally { CultureInfo.CurrentUICulture = old; }
    }

    [Fact]
    public void OfOrNull_沒有名稱回傳null()
    {
        Assert.Null(LocalizedName.OfOrNull(null, "x"));
        Assert.Equal("a", LocalizedName.OfOrNull("a", null));
    }
}
