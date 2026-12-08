using System.Globalization;
using Schedule.Web.Data.Entities;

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
    public static string Of(ShiftType s) => Of(s.Name, s.NameEn);
    public static string Of(Line l) => Of(l.Name, l.NameEn);
    public static string Of(Equipment e) => Of(e.Name, e.NameEn);
    public static string Of(TaskItem i) => Of(i.Name, i.NameEn);
    public static string Of(TaskCategory c) => Of(c.Name, c.NameEn);
    public static string Of(LeaveType t) => Of(t.Name, t.NameEn);
    public static string Of(AttendanceType t) => Of(t.Name, t.NameEn);

    /// <summary>找不到主檔時用 fallback（例如代碼）。</summary>
    public static string Of(ShiftType? s, string fallback) => s is null ? fallback : Of(s);
    public static string Of(Line? l, string fallback) => l is null ? fallback : Of(l);
    public static string Of(Equipment? e, string fallback) => e is null ? fallback : Of(e);
    public static string Of(TaskItem? i, string fallback) => i is null ? fallback : Of(i);
    public static string Of(TaskCategory? c, string fallback) => c is null ? fallback : Of(c);
    public static string Of(LeaveType? t, string fallback) => t is null ? fallback : Of(t);
    public static string Of(AttendanceType? t, string fallback) => t is null ? fallback : Of(t);

    public static string? OfOrNull(string? name, string? nameEn)
        => name is null ? null : Of(name, nameEn);
}
