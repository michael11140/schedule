using Microsoft.Extensions.Localization;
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
    /// <summary>
    /// 一張分配表的時間範圍（分鐘，和 Span 同一條軸）：平常是到班～離班；有人加班時往前、往後延長，
    /// 延長的部分以整小時對齊到班時間，列的時間才會和原本的一樣（例如 07:30、08:30…）。
    /// </summary>
    public static TimeSpanOnShift Window(ShiftType s, IEnumerable<TimeSpanOnShift>? extra = null)
    {
        var (ss, se) = LeaveCalculator.ShiftSpan(s);
        int start = ss, end = se;
        foreach (var x in extra ?? [])
        {
            if (x.Start < start) start = ss - (int)Math.Ceiling((ss - x.Start) / 60.0) * 60;
            if (x.End > end) end = x.End;
        }
        return new TimeSpanOnShift(start, end);
    }

    /// <summary>班別要畫幾列：到班到離班的小時數，不滿一小時也算一列。</summary>
    public static int HourCount(ShiftType s) => HourCount(Window(s));

    /// <summary>時間範圍要畫幾列，不滿一小時也算一列。</summary>
    public static int HourCount(TimeSpanOnShift w) => Math.Max(1, (int)Math.Ceiling((w.End - w.Start) / 60.0));

    /// <summary>每一列的開始時間（從到班時間起，每列一小時）。</summary>
    public static List<TimeOnly> Hours(ShiftType s) => Hours(Window(s));

    /// <summary>每一列的開始時間（從時間範圍的開頭起，每列一小時）。</summary>
    public static List<TimeOnly> Hours(TimeSpanOnShift w)
        => Enumerable.Range(0, HourCount(w)).Select(i => At(w.Start + i * 60)).ToList();

    /// <summary>時間軸上的分鐘換回時鐘時間（超過 24 小時、負的都繞回來）。</summary>
    public static TimeOnly At(int minutes) => TimeOnly.MinValue.AddMinutes((minutes % 1440 + 1440) % 1440);

    /// <summary>
    /// 一段時間（工作、加班）放到這個班的時間軸上：選離班最近的那一天，
    /// 所以日班 06:30–07:30 的加班在到班前、夜班凌晨 01:00 在午夜後。開始、結束都空白 = 整個班。
    /// </summary>
    public static TimeSpanOnShift Span(ShiftType s, TimeOnly? start, TimeOnly? end)
    {
        var (ss, se) = LeaveCalculator.ShiftSpan(s);
        if (start is not { } a || end is not { } b) return new TimeSpanOnShift(ss, se);
        var (x, y) = OvertimeCalculator.Span(a, b);
        return new[] { -1440, 0, 1440 }
            .Select(o => new TimeSpanOnShift(x + o, y + o))
            .OrderBy(c => Math.Max(0, Math.Max(ss - c.End, c.Start - se)))   // 和班的距離，重疊就是 0
            .ThenBy(c => Math.Abs(c.Start - ss))
            .First();
    }

    /// <summary>某個日期時間在「所屬日」時間軸上的分鐘：（日期 − 所屬日）× 1440 ＋ 當天的分鐘。</summary>
    public static int Minute(DateOnly workDate, DateOnly date, TimeOnly time)
        => (date.DayNumber - workDate.DayNumber) * 1440 + time.Hour * 60 + time.Minute;

    /// <summary>
    /// 有日期的一段時間（加班、有時間的工作）放到時間軸上：不用再猜是哪一天，直接用開始、結束日期算。
    /// 軸的 0 點是所屬日（workDate）的 0 點，所以夜班凌晨 02:00（隔天）是 1560。
    /// </summary>
    public static TimeSpanOnShift Span(DateOnly workDate, DateOnly startDate, TimeOnly start, DateOnly endDate, TimeOnly end)
        => new(Minute(workDate, startDate, start), Minute(workDate, endDate, end));

    /// <summary>一筆加班在時間軸上的位置。</summary>
    public static TimeSpanOnShift Span(Overtime o) => Span(o.WorkDate, o.StartDate, o.StartTime, o.EndDate, o.EndTime);

    /// <summary>一筆工作在這個班的時間軸上的位置：整個班＝班的到班～離班，有時間的用開始、結束日期算。</summary>
    public static TimeSpanOnShift Span(ShiftType s, WorkTask t)
        => t is { StartDate: { } sd, StartTime: { } st, EndDate: { } ed, EndTime: { } et }
            ? Span(t.WorkDate, sd, st, ed, et)
            : Span(s, null, null);

    /// <summary>軸上的分鐘換回日期＋時間：日期 = 所屬日 + floor(分鐘 / 1440)。</summary>
    public static (DateOnly Date, TimeOnly Time) FromMinute(DateOnly workDate, int minutes)
        => (workDate.AddDays((int)Math.Floor(minutes / 1440.0)), At(minutes));

    /// <summary>某一段在整條時間軸（HourCount 列）上的起點、長度百分比（由上往下），超出的部分切掉。</summary>
    public static (double Left, double Width) Percent(ShiftType s, TimeSpanOnShift span) => Percent(Window(s), span);

    /// <summary>某一段在時間範圍 w（HourCount(w) 列）上的起點、長度百分比，超出的部分切掉。</summary>
    public static (double Left, double Width) Percent(TimeSpanOnShift w, TimeSpanOnShift span)
    {
        double total = HourCount(w) * 60;
        var from = Math.Clamp((span.Start - w.Start) / total * 100, 0, 100);
        var to = Math.Clamp((span.End - w.Start) / total * 100, 0, 100);
        return (from, Math.Max(0, to - from));
    }

    /// <summary>
    /// 這段時間裡沒被班、加班蓋到的部分（要另外報加班的時段）。每段往外取整到 step 分鐘（加班以 15 分鐘為單位），
    /// 例如 19:30 下班、工作到 20:10 → 19:30–20:15。
    /// </summary>
    public static List<TimeSpanOnShift> Uncovered(TimeSpanOnShift span, IEnumerable<TimeSpanOnShift> allowed, int step = 15)
    {
        var gaps = new List<TimeSpanOnShift>();
        var at = span.Start;
        foreach (var a in allowed.OrderBy(x => x.Start))
        {
            if (a.End <= at) continue;
            if (a.Start >= span.End) break;
            if (a.Start > at) gaps.Add(new(at, a.Start));
            at = Math.Max(at, a.End);
        }
        if (at < span.End) gaps.Add(new(at, span.End));
        int Floor(int m) => (int)Math.Floor(m / (double)step) * step;
        int Ceil(int m) => (int)Math.Ceiling(m / (double)step) * step;
        return gaps.Select(g => new TimeSpanOnShift(Floor(g.Start), Ceil(g.End))).ToList();
    }

    /// <summary>這段時間是否完全落在這些時段（班、加班）裡；相連的時段算一段，例如 07:30–19:30 的班接 19:30–21:00 的加班。</summary>
    public static bool Covered(TimeSpanOnShift span, IEnumerable<TimeSpanOnShift> allowed)
    {
        var start = span.Start;
        foreach (var a in allowed.OrderBy(x => x.Start))
        {
            if (a.Start > start) break;
            if (a.End > start) start = a.End;
            if (start >= span.End) return true;
        }
        return start >= span.End;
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

    /// <summary>畫面上顯示的時間文字：整個班；開始、結束同一天是 HH:mm–HH:mm，跨日是 12/15 22:00–12/16 02:00。</summary>
    public static string TimeText(WorkTask t, IStringLocalizer L)
        => t is { StartDate: { } sd, StartTime: { } st, EndDate: { } ed, EndTime: { } et }
            ? TimeRange.Text(sd, st, ed, et) : L["整個班"].Value;

    /// <summary>畫面上顯示的時間文字：整個班或 HH:mm–HH:mm。</summary>
    public static string TimeText(TimeOnly? start, TimeOnly? end, IStringLocalizer L)
        => start is { } a && end is { } b ? Range(a, b) : L["整個班"].Value;

    /// <summary>是不是整個班（開始、結束有一個空白）；畫面要判斷時用這個，不要比對文字。</summary>
    public static bool IsWhole(TimeOnly? start, TimeOnly? end) => start is null || end is null;

    /// <summary>HH:mm–HH:mm</summary>
    public static string Range(TimeOnly start, TimeOnly end) => $"{start:HH\\:mm}–{end:HH\\:mm}";
}
