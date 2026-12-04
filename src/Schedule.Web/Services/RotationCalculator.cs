using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

public enum DayKind { Work, Off, Holiday }

/// <summary>依班組的排法算出某一天上班、休息或國定假日。純計算，不碰資料庫。</summary>
public static class RotationCalculator
{
    /// <param name="holidays">日期 → HOLIDAY / MAKEUP；只有「跟隨星期＋依國定假日」的班組會用到。</param>
    public static DayKind Resolve(Crew crew, DateOnly date, IReadOnlyDictionary<DateOnly, string>? holidays = null)
    {
        var segments = crew.Segments.OrderBy(s => s.Seq).ToList();
        var cycle = segments.Sum(s => s.Days);
        if (cycle <= 0)
            throw new InvalidOperationException($"班組 {crew.Code} 沒有設定分段");

        int index;
        if (crew.RuleType == Codes.RuleType.Weekly)
        {
            if (cycle != 7)
                throw new InvalidOperationException($"班組 {crew.Code} 跟隨星期，分段天數合計必須是 7");
            index = ((int)date.DayOfWeek + 6) % 7; // 星期一 = 0
        }
        else
        {
            if (crew.AnchorDate is not { } anchor)
                throw new InvalidOperationException($"班組 {crew.Code} 是循環排法，必須有起算日");
            index = Mod(date.DayNumber - anchor.DayNumber, cycle);
        }

        var kind = KindAt(segments, index);

        if (crew.RuleType == Codes.RuleType.Weekly && crew.FollowsHolidays && holidays is not null
            && holidays.TryGetValue(date, out var h))
        {
            if (h == Codes.HolidayKind.Holiday && kind == DayKind.Work) return DayKind.Holiday;
            if (h == Codes.HolidayKind.Makeup && kind == DayKind.Off) return DayKind.Work;
        }
        return kind;
    }

    private static DayKind KindAt(List<CrewSegment> segments, int index)
    {
        foreach (var s in segments)
        {
            if (index < s.Days)
                return s.Kind == Codes.SegmentKind.Work ? DayKind.Work : DayKind.Off;
            index -= s.Days;
        }
        throw new InvalidOperationException("index out of cycle");
    }

    private static int Mod(int a, int n) => ((a % n) + n) % n;
}
