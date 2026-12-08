using Microsoft.Extensions.Localization;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>一段休息的時間（結束早於或等於開始代表跨夜）。</summary>
public record BreakSlot(TimeOnly Start, TimeOnly End);

/// <summary>每日休息的預排：照班別的休息 1、休息 2 排；跟預排不一樣就是「已調整」。純函式，不碰資料庫。</summary>
public static class BreakPlan
{
    /// <summary>一段休息最長 4 小時（資料庫也有檢查條件）。</summary>
    public const int MaxMinutes = 240;

    /// <summary>休息以 15 分鐘為單位。</summary>
    public const int Step = 15;

    /// <summary>班別預排的休息清單。沒填、開始等於結束、超過 4 小時、跟前一段重疊的略過（資料庫放不進去）。</summary>
    public static List<BreakSlot> FromShift(ShiftType? s)
    {
        var list = new List<BreakSlot>();
        if (s is null) return list;
        foreach (var (a, b) in new[] { (s.Break1Start, s.Break1End), (s.Break2Start, s.Break2End) })
        {
            if (a is not { } x || b is not { } y || x == y) continue;
            var (lo, hi) = OvertimeCalculator.Span(x, y);
            if (hi - lo > MaxMinutes) continue;
            var d = new DateOnly(2000, 1, 1);
            if (list.Any(o => TimeRange.Overlaps(d, o.Start, o.End, d, x, y))) continue;
            list.Add(new BreakSlot(x, y));
        }
        return list;
    }

    /// <summary>實際的休息跟班別預排不同嗎？順序不同算相同；全部刪掉算不同。</summary>
    public static bool IsAdjusted(ShiftType? s, IEnumerable<BreakSlot> rows) => IsAdjusted(FromShift(s), rows);

    public static bool IsAdjusted(ShiftType? s, IEnumerable<DailyBreak> rows)
        => IsAdjusted(FromShift(s), rows.Select(r => new BreakSlot(r.StartTime, r.EndTime)));

    /// <summary>和指定的預排清單比（班別休息時間改之前的預排也用這個比）。</summary>
    public static bool IsAdjusted(IReadOnlyList<BreakSlot> plan, IEnumerable<BreakSlot> rows)
    {
        var a = plan.OrderBy(x => x.Start).ThenBy(x => x.End).ToList();
        var b = rows.OrderBy(x => x.Start).ThenBy(x => x.End).ToList();
        return !a.SequenceEqual(b);
    }

    public static bool IsAdjusted(IReadOnlyList<BreakSlot> plan, IEnumerable<DailyBreak> rows)
        => IsAdjusted(plan, rows.Select(r => new BreakSlot(r.StartTime, r.EndTime)));

    /// <summary>
    /// 新增、修改休息時的檢查：15 分鐘為單位、開始不等於結束、長度不超過 4 小時、整段落在這天的時間範圍（window）內。
    /// 回傳錯誤訊息，沒問題回傳 null。休息可以跟工作重疊，不在這裡擋；同一個人休息之間不重疊由呼叫端用 TimeRange 檢查。
    /// </summary>
    public static string? Validate(IStringLocalizer L, ShiftType shift, TimeSpanOnShift window, TimeOnly start, TimeOnly end)
    {
        if (start.Minute % Step != 0 || end.Minute % Step != 0 || start.Second != 0 || end.Second != 0)
            return L["休息時間以 15 分鐘為單位。"].Value;
        if (start == end) return L["休息的開始和結束不能相同。"].Value;
        var span = TaskTimeline.Span(shift, start, end);
        if (span.End - span.Start > MaxMinutes) return L["一段休息最長 4 小時。"].Value;
        if (span.Start < window.Start || span.End > window.End)
            return L["休息要在這天的時間範圍內（{0}）。", TaskTimeline.Range(TaskTimeline.At(window.Start), TaskTimeline.At(window.End))].Value;
        return null;
    }
}
