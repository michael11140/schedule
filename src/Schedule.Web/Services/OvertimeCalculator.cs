using Microsoft.Extensions.Localization;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>月加班的等級：0 上限內、1 超過上限、2 超過異常、3 超過最終（等於上限不算超過）。</summary>
public enum OtLevel { Within = 0, OverCap = 1, OverAbnormal = 2, OverFinal = 3 }

/// <summary>某人某月的加班時數：班別固定加班＋登記的加班，和三個上限比較（國定假日和平常日算法相同）。</summary>
public record MonthOvertime(string EmpNo, decimal Fixed, decimal Registered, decimal Cap,
    decimal AbnormalCap = OvertimeCalculator.DefaultAbnormalCap, decimal FinalCap = OvertimeCalculator.DefaultFinalCap)
{
    public decimal Total => Fixed + Registered;
    /// <summary>超過每月加班上限（＝等級 1 以上）。</summary>
    public bool IsOver => Total > Cap;
    public OtLevel Level => OvertimeCalculator.Level(Total, Cap, AbnormalCap, FinalCap);
}

/// <summary>等級在畫面上的文字與 CSS class（所有頁面共用）。</summary>
public static class OtLevelUi
{
    /// <summary>狀態文字；上限內回傳空字串。</summary>
    public static string Text(this IStringLocalizer L, OtLevel level) => level switch
    {
        OtLevel.OverCap => L["超過上限"].Value,
        OtLevel.OverAbnormal => L["超過異常"].Value,
        OtLevel.OverFinal => L["超過最終"].Value,
        _ => "",
    };

    /// <summary>文字色 class（site.css 的 .ot-lv1／.ot-lv2／.ot-lv3）；上限內回傳空字串。</summary>
    public static string Css(OtLevel level) => level == OtLevel.Within ? "" : $"ot-lv{(int)level}";

    /// <summary>這個等級對應被超過的那個上限（超過上限→上限、超過異常→異常上限、超過最終→最終上限）。</summary>
    public static decimal Limit(OtLevel level, decimal cap, decimal abnormal, decimal final) =>
        level switch { OtLevel.OverFinal => final, OtLevel.OverAbnormal => abnormal, _ => cap };
}

/// <summary>加班時數計算（不碰資料庫，方便測試）。</summary>
public static class OvertimeCalculator
{
    /// <summary>沒有班別可以參考時的每月上限、異常上限、最終上限。</summary>
    public const decimal DefaultCap = 46;
    public const decimal DefaultAbnormalCap = 60;
    public const decimal DefaultFinalCap = 80;

    /// <summary>月加班等級：超過（嚴格大於）才算，剛好等於不算。</summary>
    public static OtLevel Level(decimal total, decimal cap, decimal abnormal, decimal final) =>
        total > final ? OtLevel.OverFinal
        : total > abnormal ? OtLevel.OverAbnormal
        : total > cap ? OtLevel.OverCap
        : OtLevel.Within;

    /// <summary>換成「從當天 0 點起算的分鐘」；結束早於（或等於）開始代表跨夜。</summary>
    public static (int Start, int End) Span(TimeOnly start, TimeOnly end)
    {
        var s = start.Hour * 60 + start.Minute;
        var e = end.Hour * 60 + end.Minute;
        if (e <= s) e += 24 * 60;
        return (s, e);
    }

    public static decimal Hours(TimeOnly start, TimeOnly end)
    {
        var (s, e) = Span(start, end);
        return (e - s) / 60m;
    }

    /// <summary>有日期的區間分鐘數（結束 − 開始，跨午夜、跨日都算對）。</summary>
    public static int Minutes(DateOnly startDate, TimeOnly start, DateOnly endDate, TimeOnly end) =>
        (endDate.DayNumber - startDate.DayNumber) * 1440 + (end.Hour * 60 + end.Minute) - (start.Hour * 60 + start.Minute);

    /// <summary>一筆加班的時數：（結束日期時間 − 開始日期時間）扣掉休息，最少 0。所有加班時數都用這個算（清單、月班表、統計、上限）。</summary>
    public static decimal Hours(Overtime o) =>
        Math.Max(0, Minutes(o.StartDate, o.StartTime, o.EndDate, o.EndTime) / 60m - o.BreakMinutes / 60m);

    /// <summary>
    /// 加班預設的休息分鐘數：加班區間和班別的休息 1、2 重疊的分鐘數（跨夜也算；不讀 daily_breaks）。
    /// 沒有班別或班別沒設休息為 0。
    /// </summary>
    public static int DefaultBreak(ShiftType? shift, TimeOnly start, TimeOnly end)
    {
        var (s, e) = Span(start, end);
        return DefaultBreak(shift, s, e);
    }

    /// <summary>同上，區間用所屬日 0 點起算的分鐘（開始日期、結束日期換算出來的，可以是負的或超過 1440）。</summary>
    public static int DefaultBreak(ShiftType? shift, int s, int e)
    {
        if (shift is null) return 0;
        var minutes = 0;
        foreach (var (bs, be) in new[] { (shift.Break1Start, shift.Break1End), (shift.Break2Start, shift.Break2End) })
        {
            if (bs is not { } b0 || be is not { } b1) continue;
            var (x, y) = Span(b0, b1);
            // 休息可能落在加班區間的前一天、當天或隔天（例如夜班 00:00–01:00 的休息）
            for (var day = (int)Math.Floor(s / 1440.0) - 1; day <= (int)Math.Floor(e / 1440.0) + 1; day++)
                minutes += Math.Max(0, Math.Min(e, y + day * 1440) - Math.Max(s, x + day * 1440));
        }
        return minutes;
    }

    public enum BreakCheck { Ok, NotQuarter, TooLong }

    /// <summary>休息分鐘的驗證：15 的倍數、0 ≤ 休息 &lt; 加班區間長度。</summary>
    public static BreakCheck CheckBreak(TimeOnly start, TimeOnly end, int breakMinutes)
    {
        if (breakMinutes < 0 || breakMinutes % 15 != 0) return BreakCheck.NotQuarter;
        var (s, e) = Span(start, end);
        return CheckBreak(e - s, breakMinutes);
    }

    /// <summary>同上，直接給區間長度（分鐘）；有日期的區間用這個。</summary>
    public static BreakCheck CheckBreak(int lengthMinutes, int breakMinutes)
    {
        if (breakMinutes < 0 || breakMinutes % 15 != 0) return BreakCheck.NotQuarter;
        return breakMinutes >= lengthMinutes ? BreakCheck.TooLong : BreakCheck.Ok;
    }

    /// <summary>同一天的兩段時間是否重疊（相接不算重疊）。</summary>
    public static bool Overlaps(TimeOnly start1, TimeOnly end1, TimeOnly start2, TimeOnly end2)
    {
        var (s1, e1) = Span(start1, end1);
        var (s2, e2) = Span(start2, end2);
        return s1 < e2 && s2 < e1;
    }

    /// <summary>班別每天的固定加班時數；沒設定為 0。</summary>
    public static decimal FixedHours(ShiftType shift) =>
        shift.FixedOtStart is { } s && shift.FixedOtEnd is { } e ? Hours(s, e) : 0;

    /// <summary>
    /// 一個月內每個人的加班合計。attendances、overtimes 只放同一個月的資料。
    /// 固定加班＝每個上班日（有班別）加上該班別的固定加班，登記＝登記的加班；國定假日和平常日算法相同。
    /// 上限：當月最後一個有班別的日子所屬班別的上限。
    /// </summary>
    public static Dictionary<string, MonthOvertime> MonthTotals(
        IEnumerable<Attendance> attendances,
        IEnumerable<Overtime> overtimes,
        IReadOnlyDictionary<string, ShiftType> shifts)
    {
        var registered = new Dictionary<string, decimal>();
        foreach (var o in overtimes)
            registered[o.EmpNo] = registered.GetValueOrDefault(o.EmpNo) + Hours(o);

        var result = new Dictionary<string, MonthOvertime>();
        foreach (var g in attendances.GroupBy(a => a.EmpNo))
        {
            decimal fixedHours = 0;
            var cap = DefaultCap; var abnormal = DefaultAbnormalCap; var final = DefaultFinalCap;
            foreach (var a in g.OrderBy(a => a.WorkDate))
            {
                if (a.ShiftCode is null || !shifts.TryGetValue(a.ShiftCode, out var shift)) continue;
                (cap, abnormal, final) = (shift.MonthlyOtCap, shift.AbnormalOtCap, shift.FinalOtCap);
                if (a.AttendanceCode == Codes.Attendance.Work) fixedHours += FixedHours(shift);
            }
            result[g.Key] = new MonthOvertime(g.Key, fixedHours, registered.GetValueOrDefault(g.Key), cap, abnormal, final);
        }
        // 有加班紀錄但當月沒有出勤資料的人（理論上不會發生，保險起見）
        foreach (var emp in registered.Keys.Where(e => !result.ContainsKey(e)).ToList())
            result[emp] = new MonthOvertime(emp, 0, registered[emp], DefaultCap);
        return result;
    }

    /// <summary>沒有班別可以參考時（例如休息日）的每日工時上限。</summary>
    public const decimal DefaultDailyCap = 12;

    /// <summary>班別一天的上班時數：到班～離班扣掉休息。</summary>
    public static decimal ShiftWorkHours(ShiftType s)
    {
        var h = Hours(s.AttendStart, s.AttendEnd);
        if (s.Break1Start is { } b1s && s.Break1End is { } b1e) h -= Hours(b1s, b1e);
        if (s.Break2Start is { } b2s && s.Break2End is { } b2e) h -= Hours(b2s, b2e);
        return Math.Max(0, h);
    }

    /// <summary>某人某天的工時與上限：上班日＝班別上班時數－請假＋加班；休息日、整天請假只算加班。</summary>
    public static (decimal Hours, decimal Cap) DayHours(Attendance a,
        IReadOnlyDictionary<string, ShiftType> shifts, IEnumerable<Overtime> dayOvertimes,
        IEnumerable<Leave>? dayLeaves = null)
    {
        var shift = a.ShiftCode is { } c ? shifts.GetValueOrDefault(c) : null;
        var work = a.AttendanceCode == Codes.Attendance.Work && shift is not null
            ? Math.Max(0, ShiftWorkHours(shift) - (dayLeaves ?? []).Sum(l => LeaveCalculator.Hours(shift, l.StartTime, l.EndTime)))
            : 0;
        var ot = dayOvertimes.Sum(Hours);
        return (work + ot, shift?.DailyHourCap ?? DefaultDailyCap);
    }

    /// <summary>畫面顯示用：2 → "2"、1.5 → "1.5"、0.25 → "0.25"（5 分鐘的倍數最多兩位小數，不會四捨五入出誤差）。</summary>
    public static string Format(decimal hours) => hours.ToString("0.##");
}
