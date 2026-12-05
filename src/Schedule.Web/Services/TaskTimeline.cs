using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>時間軸上的一段：從班別到班時間起算的分鐘（跨夜的班會超過 1440）。</summary>
public record TimeSpanOnShift(int Start, int End)
{
    public bool Overlaps(TimeSpanOnShift o) => Start < o.End && o.Start < End;
}

/// <summary>
/// 工作分配畫面的時間軸（不碰資料庫，方便測試）。
/// 每個人一直行，從班別的到班時間開始、每小時一橫列；工作畫成色塊，同一個人時間重疊的工作左右並排（車道）。
/// </summary>
public static class TaskTimeline
{
    /// <summary>班別要畫幾列：到班到離班的小時數，不滿一小時也算一列。</summary>
    public static int HourCount(ShiftType s)
    {
        var (a, b) = LeaveCalculator.ShiftSpan(s);
        return Math.Max(1, (int)Math.Ceiling((b - a) / 60.0));
    }

    /// <summary>每一列的開始時間（從到班時間起，每列一小時）。</summary>
    public static List<TimeOnly> Hours(ShiftType s)
        => Enumerable.Range(0, HourCount(s)).Select(i => s.AttendStart.AddMinutes(i * 60)).ToList();

    /// <summary>工作在這個班的時間軸上的位置；開始、結束都空白 = 整個班。</summary>
    public static TimeSpanOnShift Span(ShiftType s, TimeOnly? start, TimeOnly? end)
    {
        if (start is not { } a || end is not { } b)
        {
            var (ss, se) = LeaveCalculator.ShiftSpan(s);
            return new TimeSpanOnShift(ss, se);
        }
        var (x, y) = LeaveCalculator.LeaveSpan(s, a, b);
        return new TimeSpanOnShift(x, y);
    }

    /// <summary>某一段在整條時間軸（HourCount 列）上的起點、長度百分比（由上往下），超出的部分切掉。</summary>
    public static (double Left, double Width) Percent(ShiftType s, TimeSpanOnShift span)
    {
        var (ss, _) = LeaveCalculator.ShiftSpan(s);
        double total = HourCount(s) * 60;
        var from = Math.Clamp((span.Start - ss) / total * 100, 0, 100);
        var to = Math.Clamp((span.End - ss) / total * 100, 0, 100);
        return (from, Math.Max(0, to - from));
    }

    /// <summary>
    /// 把一個人的工作排進車道：依開始時間排序，放進第一條還沒被佔用的車道。
    /// 回傳每筆的車道編號（從 0 起）和總共幾條。
    /// </summary>
    public static (Dictionary<T, int> Lane, int Count) Lanes<T>(IEnumerable<(T Key, TimeSpanOnShift Span)> items) where T : notnull
    {
        var ends = new List<int>();   // 每條車道目前最後的結束時間
        var lane = new Dictionary<T, int>();
        foreach (var (key, span) in items.OrderBy(i => i.Span.Start).ThenByDescending(i => i.Span.End))
        {
            var i = ends.FindIndex(e => e <= span.Start);
            if (i < 0) { ends.Add(span.End); i = ends.Count - 1; }
            else ends[i] = span.End;
            lane[key] = i;
        }
        return (lane, Math.Max(1, ends.Count));
    }

    /// <summary>和同一個人其他工作時間重疊的那些。</summary>
    public static HashSet<T> Overlapping<T>(IReadOnlyList<(T Key, TimeSpanOnShift Span)> items) where T : notnull
    {
        var hit = new HashSet<T>();
        for (var i = 0; i < items.Count; i++)
            for (var j = i + 1; j < items.Count; j++)
                if (items[i].Span.Overlaps(items[j].Span))
                {
                    hit.Add(items[i].Key);
                    hit.Add(items[j].Key);
                }
        return hit;
    }

    /// <summary>工作時間是否落在班別的到班～離班之內（整個班一定是）。</summary>
    public static bool Within(ShiftType s, TimeOnly? start, TimeOnly? end)
        => start is not { } a || end is not { } b || LeaveCalculator.Within(s, a, b);

    /// <summary>工作項目能不能用在這個機台類型：項目沒限定類型、或機台沒填類型、或類型相符（不分大小寫）。</summary>
    public static bool Fits(IReadOnlyCollection<string> itemTypes, string? equipType)
        => itemTypes.Count == 0 || string.IsNullOrWhiteSpace(equipType)
           || itemTypes.Contains(equipType.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>畫面上顯示的時間文字：整個班或 HH:mm–HH:mm。</summary>
    public static string TimeText(TimeOnly? start, TimeOnly? end)
        => start is { } a && end is { } b ? $"{a:HH\\:mm}–{b:HH\\:mm}" : "整個班";
}
