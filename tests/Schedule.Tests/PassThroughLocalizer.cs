using System.Globalization;
using Microsoft.Extensions.Localization;

namespace Schedule.Tests;

/// <summary>測試用：不翻譯，直接用中文原文（key）當格式字串。</summary>
public class PassThroughLocalizer : IStringLocalizer
{
    public LocalizedString this[string name] => new(name, name, resourceNotFound: true);

    public LocalizedString this[string name, params object[] arguments] =>
        new(name, string.Format(CultureInfo.InvariantCulture, name, arguments), resourceNotFound: true);

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
}

/// <summary>測試用：給需要 <c>IStringLocalizer&lt;SharedResource&gt;</c> 的 Controller。</summary>
public class PassThroughLocalizer<T> : PassThroughLocalizer, IStringLocalizer<T>;
