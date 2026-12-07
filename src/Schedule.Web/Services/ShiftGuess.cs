namespace Schedule.Web.Services;

/// <summary>
/// 休息日沒有班別，但要預填加班時段、休息時需要「他的班別」：
/// 取當天有班別就用當天的；否則用前面最近一天有班別的；再不然用後面最近一天的。
/// </summary>
public static class ShiftGuess
{
    public static string? Nearest(IEnumerable<(DateOnly Date, string? ShiftCode)> days, DateOnly date)
    {
        string? before = null, after = null;
        DateOnly beforeDate = DateOnly.MinValue, afterDate = DateOnly.MaxValue;
        foreach (var (d, code) in days)
        {
            if (code is null) continue;
            if (d == date) return code;
            if (d < date && d > beforeDate) { before = code; beforeDate = d; }
            else if (d > date && d < afterDate) { after = code; afterDate = d; }
        }
        return before ?? after;
    }
}
