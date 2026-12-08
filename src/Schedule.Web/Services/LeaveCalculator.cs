using Microsoft.Extensions.Localization;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>月班表格子裡的一段請假：從左邊 From% 到 To%，塗上假別顏色。</summary>
public record LeaveBand(double From, double To, string Color);

/// <summary>
/// 請假時數計算（不碰資料庫，方便測試）。
/// 請假時間都放在「當天班別的時間軸」上看：從到班時間起算，跨夜的班別（例如 20:00–08:00）也能正確比較。
/// </summary>
public static class LeaveCalculator
{
    /// <summary>班別的時間軸：到班、離班換成分鐘，離班早於到班代表跨夜。</summary>
    public static (int Start, int End) ShiftSpan(ShiftType s) => OvertimeCalculator.Span(s.AttendStart, s.AttendEnd);

    /// <summary>某個時間點在班別時間軸上的位置（早於到班的時間算隔天）。</summary>
    public static int Pos(ShiftType s, TimeOnly t)
    {
        var (start, _) = ShiftSpan(s);
        var m = t.Hour * 60 + t.Minute;
        return m < start ? m + 24 * 60 : m;
    }

    /// <summary>請假這段在班別時間軸上的起訖；結束等於到班時間時視為離班（整個班）。</summary>
    public static (int Start, int End) LeaveSpan(ShiftType s, TimeOnly start, TimeOnly end)
    {
        var a = Pos(s, start);
        var b = Pos(s, end);
        if (b <= a) b += 24 * 60;
        return (a, b);
    }

    /// <summary>請假時段是否完全落在班別的到班～離班之內。</summary>
    public static bool Within(ShiftType s, TimeOnly start, TimeOnly end)
    {
        var (ss, se) = ShiftSpan(s);
        var (ls, le) = LeaveSpan(s, start, end);
        return ls >= ss && le <= se;
    }

    /// <summary>請假時數：這段時間扣掉和休息時間重疊的部分。沒有班別時直接算起訖。</summary>
    public static decimal Hours(ShiftType? s, TimeOnly start, TimeOnly end)
    {
        if (s is null) return OvertimeCalculator.Hours(start, end);
        var (ls, le) = LeaveSpan(s, start, end);
        var minutes = le - ls;
        foreach (var (bs, be) in Breaks(s))
            minutes -= Math.Max(0, Math.Min(le, be) - Math.Max(ls, bs));
        return Math.Max(0, minutes) / 60m;
    }

    /// <summary>一天的請假是否已經蓋滿整個班（請假時數 ≥ 班別上班時數）。</summary>
    public static bool IsFullDay(ShiftType s, IEnumerable<Leave> leaves)
    {
        var work = OvertimeCalculator.ShiftWorkHours(s);
        return work > 0 && leaves.Sum(l => Hours(s, l.StartTime, l.EndTime)) >= work;
    }

    /// <summary>格子上色用：每段請假佔整個班的百分比位置。</summary>
    public static List<LeaveBand> Bands(ShiftType s, IEnumerable<Leave> leaves, IReadOnlyDictionary<string, LeaveType> types)
    {
        var (ss, se) = ShiftSpan(s);
        double len = se - ss;
        return leaves
            .Select(l =>
            {
                var (ls, le) = LeaveSpan(s, l.StartTime, l.EndTime);
                var from = Math.Clamp((ls - ss) / len * 100, 0, 100);
                var to = Math.Clamp((le - ss) / len * 100, 0, 100);
                return new LeaveBand(from, to, types.GetValueOrDefault(l.LeaveCode)?.Color ?? "#F4B084");
            })
            .Where(b => b.To > b.From)
            .OrderBy(b => b.From)
            .ToList();
    }

    /// <summary>CSS 背景：底色是班別顏色，請假的部分換成假別顏色（由左到右）。</summary>
    public static string Background(string baseColor, IEnumerable<LeaveBand> bands)
    {
        var stops = new List<string>();
        double at = 0;
        foreach (var b in bands)
        {
            if (b.From > at) stops.Add($"{baseColor} {F(at)}% {F(b.From)}%");
            stops.Add($"{b.Color} {F(Math.Max(at, b.From))}% {F(b.To)}%");
            at = Math.Max(at, b.To);
        }
        if (stops.Count == 0) return baseColor;
        if (at < 100) stops.Add($"{baseColor} {F(at)}% 100%");
        return $"linear-gradient(to right, {string.Join(", ", stops)})";
    }

    /// <summary>
    /// 把一段連續的請假時間（例如 12/5 13:00 ～ 12/7 12:00）依每個上班日的班切開：
    /// 每天取「請假時間」和「那天班別的到班～離班」重疊的部分。沒有重疊的日子不產生。
    /// workDays 是可以請假的日子（上班日）和當天的班別；跨夜班從前一天開始算，所以呼叫端要多給前一天。
    /// </summary>
    public static List<(DateOnly Date, TimeOnly Start, TimeOnly End)> Split(
        DateTime from, DateTime to, IEnumerable<(DateOnly Date, ShiftType Shift)> workDays)
    {
        var result = new List<(DateOnly, TimeOnly, TimeOnly)>();
        foreach (var (date, shift) in workDays.OrderBy(w => w.Date))
        {
            var (ss, se) = ShiftSpan(shift);
            var dayStart = date.ToDateTime(TimeOnly.MinValue);
            var shiftFrom = dayStart.AddMinutes(ss);
            var shiftTo = dayStart.AddMinutes(se);
            var a = from > shiftFrom ? from : shiftFrom;
            var b = to < shiftTo ? to : shiftTo;
            if (b > a) result.Add((date, TimeOnly.FromDateTime(a), TimeOnly.FromDateTime(b)));
        }
        return result;
    }

    /// <summary>整天請假時格子顯示的字。</summary>
    public static string Short(LeaveType t, IStringLocalizer L) =>
        string.IsNullOrWhiteSpace(t.ShortName) ? (LocalizedName.Of(t) is { Length: > 0 } n ? n[..1] : L["假"].Value) : t.ShortName;

    private static IEnumerable<(int, int)> Breaks(ShiftType s)
    {
        if (s.Break1Start is { } a && s.Break1End is { } b) yield return LeaveSpan(s, a, b);
        if (s.Break2Start is { } c && s.Break2End is { } d) yield return LeaveSpan(s, c, d);
    }

    private static string F(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
