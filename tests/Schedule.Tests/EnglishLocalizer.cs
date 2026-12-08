using System.Globalization;
using System.Xml.Linq;
using Microsoft.Extensions.Localization;

namespace Schedule.Tests;

/// <summary>測試用：用真的 SharedResource.en.resx 當英文翻譯；找不到的 key 回原文（和網站一樣）。</summary>
public sealed class EnglishLocalizer : IStringLocalizer
{
    public static readonly EnglishLocalizer Instance = new();

    readonly Dictionary<string, string> _map;

    EnglishLocalizer()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Schedule.Web", "Schedule.Web.csproj")))
            dir = dir.Parent;
        Assert.True(dir is not null, "找不到 src/Schedule.Web");
        var path = Path.Combine(dir!.FullName, "src", "Schedule.Web", "Resources", "SharedResource.en.resx");
        _map = XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!, StringComparer.Ordinal);
    }

    public LocalizedString this[string name] => Get(name, []);
    public LocalizedString this[string name, params object[] arguments] => Get(name, arguments);

    LocalizedString Get(string name, object[] args)
    {
        var found = _map.TryGetValue(name, out var v);
        return new LocalizedString(name, string.Format(CultureInfo.InvariantCulture, found ? v! : name, args), !found);
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
}
