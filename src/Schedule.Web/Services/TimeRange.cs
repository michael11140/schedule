namespace Schedule.Web.Services;

/// <summary>跨日期的時間區間比較（和資料庫排除條件同一個算法：日期＋時間，結束早於或等於開始代表隔天）。</summary>
public static class TimeRange
{
    /// <summary>某天的一段時間換成實際的起訖；結束早於或等於開始代表跨夜（結束在隔天）。</summary>
    public static (DateTime Start, DateTime End) Range(DateOnly date, TimeOnly start, TimeOnly end)
    {
        var a = date.ToDateTime(start);
        var b = date.ToDateTime(end);
        if (end <= start) b = b.AddDays(1);
        return (a, b);
    }

    /// <summary>兩段是否重疊；首尾相接不算重疊。</summary>
    public static bool Overlaps(DateOnly dateA, TimeOnly startA, TimeOnly endA, DateOnly dateB, TimeOnly startB, TimeOnly endB)
    {
        var (a1, a2) = Range(dateA, startA, endA);
        var (b1, b2) = Range(dateB, startB, endB);
        return a1 < b2 && b1 < a2;
    }
}
