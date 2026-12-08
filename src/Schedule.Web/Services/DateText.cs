using System.Globalization;
using Microsoft.Extensions.Localization;

namespace Schedule.Web.Services;

/// <summary>
/// 畫面上的日期與星期文字。日期一律 yyyy/MM/dd（中英文相同）；星期名稱、月份標題走多語言。
/// 例：<c>2026/12/08（二）</c>／<c>2026/12/08 (Tue)</c>、<c>2026 年 12 月</c>／<c>December 2026</c>。
/// </summary>
public static class DateText
{
    /// <summary>2026/12/08</summary>
    public static string Date(DateOnly d) => d.ToString("yyyy'/'MM'/'dd", CultureInfo.InvariantCulture);

    /// <summary>2026/12/08</summary>
    public static string Date(DateTime d) => d.ToString("yyyy'/'MM'/'dd", CultureInfo.InvariantCulture);

    /// <summary>2026/12/08 09:30</summary>
    public static string DateAndTime(DateTime d) => d.ToString("yyyy'/'MM'/'dd HH':'mm", CultureInfo.InvariantCulture);

    /// <summary>短日期 12/8（訊息用）。</summary>
    public static string ShortDate(DateOnly d) => d.ToString("M'/'d", CultureInfo.InvariantCulture);

    /// <summary>短日期加時間 12/8 09:30（訊息用）。</summary>
    public static string ShortDateTime(DateTime d) => d.ToString("M'/'d HH':'mm", CultureInfo.InvariantCulture);

    /// <summary>星期：中文「日一二三四五六」，英文 Sun…Sat。</summary>
    public static string Weekday(DayOfWeek day, IStringLocalizer L) => day switch
    {
        DayOfWeek.Sunday => L["日"].Value,
        DayOfWeek.Monday => L["一"].Value,
        DayOfWeek.Tuesday => L["二"].Value,
        DayOfWeek.Wednesday => L["三"].Value,
        DayOfWeek.Thursday => L["四"].Value,
        DayOfWeek.Friday => L["五"].Value,
        _ => L["六"].Value,
    };

    /// <summary>日期加星期：<c>2026/12/08（二）</c>、英文 <c>2026/12/08 (Tue)</c>。</summary>
    public static string DateWithWeekday(DateOnly d, IStringLocalizer L)
        => Date(d) + L["（{0}）", Weekday(d.DayOfWeek, L)].Value;

    /// <summary>月份標題：<c>2026 年 12 月</c>、英文 <c>December 2026</c>。</summary>
    public static string Month(int year, int month, IStringLocalizer L)
    {
        var name = month switch
        {
            1 => L["1 月"].Value, 2 => L["2 月"].Value, 3 => L["3 月"].Value, 4 => L["4 月"].Value,
            5 => L["5 月"].Value, 6 => L["6 月"].Value, 7 => L["7 月"].Value, 8 => L["8 月"].Value,
            9 => L["9 月"].Value, 10 => L["10 月"].Value, 11 => L["11 月"].Value, _ => L["12 月"].Value,
        };
        return L["{0} 年 {1}", year.ToString(CultureInfo.InvariantCulture), name].Value;
    }

    /// <summary>月份標題（取 d 的年月）。</summary>
    public static string Month(DateOnly d, IStringLocalizer L) => Month(d.Year, d.Month, L);
}
