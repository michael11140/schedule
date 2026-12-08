using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

public enum DayKind { Work, Off }

/// <summary>依班組的排法算出某一天上班或休息。國定假日不在這裡處理，由班別決定（見 SchedulePlanner）。純計算，不碰資料庫。</summary>
public static class RotationCalculator
{
    public static DayKind Resolve(Crew crew, DateOnly date)
    {
        var segments = crew.Segments.OrderBy(s => s.Seq).ToList();
        var cycle = segments.Sum(s => s.Days);
        if (cycle <= 0)
            throw new InvalidOperationException($"班組 {crew.Code} 沒有設定分段"); // i18n-skip：程式錯誤（開發者看）

        int index;
        if (crew.RuleType == Codes.RuleType.Weekly)
        {
            if (cycle != 7)
                throw new InvalidOperationException($"班組 {crew.Code} 跟隨星期，分段天數合計必須是 7"); // i18n-skip：程式錯誤（開發者看）
            index = ((int)date.DayOfWeek + 6) % 7; // 星期一 = 0
        }
        else
        {
            if (crew.AnchorDate is not { } anchor)
                throw new InvalidOperationException($"班組 {crew.Code} 是循環排法，必須有起算日"); // i18n-skip：程式錯誤（開發者看）
            index = Mod(date.DayNumber - anchor.DayNumber, cycle);
        }

        return KindAt(segments, index);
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
