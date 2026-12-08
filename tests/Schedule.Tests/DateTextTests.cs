using System.Globalization;
using System.Xml.Linq;
using Microsoft.Extensions.Localization;
using Schedule.Web.Services;

namespace Schedule.Tests;

public class DateTextTests
{
    /// <summary>用真的 en.resx 當英文翻譯；找不到的 key 回原文（和網站一樣）。</summary>
    sealed class ResxLocalizer(Dictionary<string, string> map) : IStringLocalizer
    {
        public LocalizedString this[string name] => Get(name, []);
        public LocalizedString this[string name, params object[] arguments] => Get(name, arguments);

        LocalizedString Get(string name, object[] args)
        {
            var found = map.TryGetValue(name, out var v);
            return new LocalizedString(name, string.Format(CultureInfo.InvariantCulture, found ? v! : name, args), !found);
        }

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    static readonly IStringLocalizer Zh = new PassThroughLocalizer();
    static readonly IStringLocalizer En = LoadEn();

    static IStringLocalizer LoadEn()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Schedule.Web", "Schedule.Web.csproj")))
            dir = dir.Parent;
        Assert.True(dir is not null, "找不到 src/Schedule.Web");
        var path = Path.Combine(dir!.FullName, "src", "Schedule.Web", "Resources", "SharedResource.en.resx");
        var map = XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!, StringComparer.Ordinal);
        return new ResxLocalizer(map);
    }

    [Fact]
    public void 日期格式中英文一樣_補零()
    {
        Assert.Equal("2026/12/08", DateText.Date(new DateOnly(2026, 12, 8)));
        Assert.Equal("2026/01/05", DateText.Date(new DateTime(2026, 1, 5, 13, 0, 0)));
        Assert.Equal("2026/01/05 09:30", DateText.DateAndTime(new DateTime(2026, 1, 5, 9, 30, 0)));
    }

    [Fact]
    public void 日期不受目前文化影響()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("2026/12/08", DateText.Date(new DateOnly(2026, 12, 8)));
            Assert.Equal("2026/12/08 09:30", DateText.DateAndTime(new DateTime(2026, 12, 8, 9, 30, 0)));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void 星期_中文()
    {
        // 2026/12/06 是星期日
        var sun = new DateOnly(2026, 12, 6);
        Assert.Equal(["日", "一", "二", "三", "四", "五", "六"],
            Enumerable.Range(0, 7).Select(i => DateText.Weekday(sun.AddDays(i).DayOfWeek, Zh)));
    }

    [Fact]
    public void 星期_英文()
    {
        var sun = new DateOnly(2026, 12, 6);
        Assert.Equal(["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"],
            Enumerable.Range(0, 7).Select(i => DateText.Weekday(sun.AddDays(i).DayOfWeek, En)));
    }

    [Fact]
    public void 日期加星期_中文與英文()
    {
        var d = new DateOnly(2026, 12, 8); // 星期二
        Assert.Equal("2026/12/08（二）", DateText.DateWithWeekday(d, Zh));
        Assert.Equal("2026/12/08 (Tue)", DateText.DateWithWeekday(d, En));
    }

    [Fact]
    public void 月份標題_中文與英文()
    {
        Assert.Equal("2026 年 12 月", DateText.Month(2026, 12, Zh));
        Assert.Equal("2026 年 2 月", DateText.Month(new DateOnly(2026, 2, 1), Zh));
        Assert.Equal("December 2026", DateText.Month(2026, 12, En));
        Assert.Equal("February 2026", DateText.Month(new DateOnly(2026, 2, 1), En));
    }

    [Fact]
    public void 十二個月英文名稱都有翻()
    {
        var names = Enumerable.Range(1, 12).Select(m => DateText.Month(2026, m, En)).ToList();
        Assert.All(names, n => Assert.EndsWith(" 2026", n));
        Assert.Equal(12, names.Distinct().Count());
        Assert.DoesNotContain(names, n => n.Any(c => c is >= '一' and <= '鿿'));
    }
}
