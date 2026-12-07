namespace Schedule.Web.Services;

/// <summary>
/// 以「日期＋時間」比較時段（不碰資料庫，方便測試）。結束早於或等於開始代表跨夜（結束落在隔天）。
/// 和資料庫的排除條件（work_date + start_time ～ work_date + end_time，首尾相接不算重疊）同一個算法。
/// </summary>
public static class TimeRange
{
    /// <summary>一段時間的實際起訖時間點；結束早於或等於開始時結束算隔天。</summary>
    public static (DateTime Start, DateTime End) Span(DateOnly date, TimeOnly start, TimeOnly end)
    {
        var s = date.ToDateTime(start);
        var e = date.ToDateTime(end);
        if (end <= start) e = e.AddDays(1);
        return (s, e);
    }

    /// <summary>兩段時間是否重疊；首尾相接（A 的結束＝B 的開始）不算。</summary>
    public static bool Overlaps(DateOnly dateA, TimeOnly startA, TimeOnly endA, DateOnly dateB, TimeOnly startB, TimeOnly endB)
    {
        var (s1, e1) = Span(dateA, startA, endA);
        var (s2, e2) = Span(dateB, startB, endB);
        return s1 < e2 && s2 < e1;
    }

    /// <summary>畫面顯示用：18:00–20:00。</summary>
    public static string Text(TimeOnly start, TimeOnly end) => $"{start:HH\\:mm}–{end:HH\\:mm}";
}
