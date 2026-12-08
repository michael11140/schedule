using System.Globalization;

namespace Schedule.Web.Services;

/// <summary>
/// 主檔名稱的顯示：英文介面且有填英文名稱 → 英文名稱，否則用中文名稱。
/// 適用班別、假別、出勤狀態、工作類別／項目、產線、機台。人名不翻。
/// </summary>
public static class LocalizedName
{
    /// <summary>依目前介面語言（<see cref="CultureInfo.CurrentUICulture"/>）決定。</summary>
    public static string Of(string name, string? nameEn) => Of(name, nameEn, CultureInfo.CurrentUICulture);

    public static string Of(string name, string? nameEn, CultureInfo culture)
        => culture.TwoLetterISOLanguageName == "en" && !string.IsNullOrWhiteSpace(nameEn) ? nameEn.Trim() : name;

    /// <summary>名稱可能為空（沒有資料的欄位）時用。</summary>
    public static string? OfOrNull(string? name, string? nameEn)
        => name is null ? null : Of(name, nameEn);
}
