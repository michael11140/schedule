using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>
/// 休息規則（只提醒，不擋）：連續工作超過 4 小時要休息累計 30 分鐘。純函式，所有時間都是同一條時間軸上的分鐘（見 TaskTimeline.Span）。
/// 這個規則只用來在分配表上提醒，不參與任何時數計算（請假、加班、統計都不讀每日休息）。
/// </summary>
public static class BreakRule
{
    public const int MaxWorkMinutes = 240;
    public const int RestMinutes = 30;

    /// <summary>出勤區間（工作時間）：班別到班～離班，加上加班，扣掉請假。不是工作任務的時間。</summary>
    public static List<TimeSpanOnShift> WorkWindows(ShiftType shift, IEnumerable<Overtime> overtimes, IEnumerable<Leave> leaves)
    {
        var all = new List<TimeSpanOnShift> { TaskTimeline.Span(shift, null, null) };
        all.AddRange(overtimes.Select(o => TaskTimeline.Span(shift, o.StartTime, o.EndTime)));
        var result = Merge(all);
        foreach (var l in leaves)
            result = Subtract(result, TaskTimeline.Span(shift, l.StartTime, l.EndTime));
        return result;
    }

    /// <summary>
    /// 沿時間軸累計工作分鐘 w、休息分鐘 b（休息和工作重疊的那段算休息）；b ≥ 30 時 w、b 歸零；
    /// w 超過 240 時記一筆違反（起＝這輪開始，迄＝w 達 240 的時間點），之後重新開始一輪。
    /// 最早上班到最晚下班之間，不是工作的分鐘（班和加班之間的空檔、下班後、請假）和休息一樣算休息，所以空檔滿 30 分鐘也會歸零。
    /// </summary>
    public static List<TimeSpanOnShift> Check(IEnumerable<TimeSpanOnShift> workWindows, IEnumerable<TimeSpanOnShift> breaks)
    {
        var work = Merge(workWindows);
        var rest = breaks.ToList();
        var result = new List<TimeSpanOnShift>();
        if (work.Count == 0) return result;

        int w = 0, b = 0, roundStart = 0;
        var end = work.Max(x => x.End);
        for (var m = work.Min(x => x.Start); m < end; m++)
        {
            if (rest.Any(x => x.Start <= m && m < x.End) || !work.Any(x => x.Start <= m && m < x.End)) b++;
            else
            {
                if (w == 0) roundStart = m;
                if (w == MaxWorkMinutes)
                {
                    result.Add(new TimeSpanOnShift(roundStart, m));
                    w = 0; b = 0; roundStart = m;
                }
                w++;
            }
            if (b >= RestMinutes) { w = 0; b = 0; }
        }
        return result;
    }

    /// <summary>
    /// 畫面用：每一段「中間沒休息滿 30 分鐘」的連續工作，工作分鐘超過 240 的整段（起＝第一分鐘工作，迄＝最後一分鐘工作結束）
    /// 和其中的工作分鐘數（不含中間不滿 30 分鐘的休息）。跟 Check 同一套累計規則（出勤區間內不是工作的空檔也算休息），但不切成每 4 小時一筆。
    /// </summary>
    public static List<(TimeSpanOnShift Span, int WorkMinutes)> LongStretches(IEnumerable<TimeSpanOnShift> workWindows, IEnumerable<TimeSpanOnShift> breaks)
    {
        var work = Merge(workWindows);
        var rest = breaks.ToList();
        var result = new List<(TimeSpanOnShift, int)>();
        if (work.Count == 0) return result;

        int w = 0, b = 0, start = 0, last = 0;
        void Flush()
        {
            if (w > MaxWorkMinutes) result.Add((new TimeSpanOnShift(start, last), w));
            w = 0; b = 0;
        }
        var end = work.Max(x => x.End);
        for (var m = work.Min(x => x.Start); m < end; m++)
        {
            if (rest.Any(x => x.Start <= m && m < x.End) || !work.Any(x => x.Start <= m && m < x.End)) b++;
            else
            {
                if (w == 0) start = m;
                w++;
                last = m + 1;
            }
            if (b >= RestMinutes) Flush();
        }
        Flush();
        return result;
    }

    /// <summary>合併重疊或相接的區間，由小到大。</summary>
    public static List<TimeSpanOnShift> Merge(IEnumerable<TimeSpanOnShift> spans)
    {
        var result = new List<TimeSpanOnShift>();
        foreach (var s in spans.Where(s => s.End > s.Start).OrderBy(s => s.Start))
        {
            if (result.Count > 0 && s.Start <= result[^1].End)
                result[^1] = result[^1] with { End = Math.Max(result[^1].End, s.End) };
            else result.Add(s);
        }
        return result;
    }

    /// <summary>從區間清單扣掉一段。</summary>
    public static List<TimeSpanOnShift> Subtract(IEnumerable<TimeSpanOnShift> spans, TimeSpanOnShift cut)
    {
        var result = new List<TimeSpanOnShift>();
        foreach (var s in spans)
        {
            if (!s.Overlaps(cut)) { result.Add(s); continue; }
            if (s.Start < cut.Start) result.Add(new TimeSpanOnShift(s.Start, cut.Start));
            if (cut.End < s.End) result.Add(new TimeSpanOnShift(cut.End, s.End));
        }
        return result;
    }
}
