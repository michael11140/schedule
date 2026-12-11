namespace Schedule.Web.Services;

/// <summary>班別時段的時間欄位規則（純函式；Controller 把結果轉成欄位下方的錯誤訊息）。</summary>
public static class ShiftRules
{
    public enum PairCheck { Ok, Incomplete, Same }

    /// <summary>開始、結束要一起填（選填的可以兩個都空）；開始不能等於結束（結束早於開始＝跨午夜，不用驗證）。</summary>
    public static PairCheck CheckPair(TimeOnly? start, TimeOnly? end)
    {
        if (start is null && end is null) return PairCheck.Ok;
        if (start is null || end is null) return PairCheck.Incomplete;
        return start == end ? PairCheck.Same : PairCheck.Ok;
    }

    public enum CapCheck { Ok, AbnormalBelowCap, FinalBelowAbnormal }

    /// <summary>每月加班上限 ≤ 異常上限 ≤ 最終上限（可以相等）。先檢查異常，再檢查最終。</summary>
    public static CapCheck CheckCaps(decimal cap, decimal abnormal, decimal final)
    {
        if (abnormal < cap) return CapCheck.AbnormalBelowCap;
        return final < abnormal ? CapCheck.FinalBelowAbnormal : CapCheck.Ok;
    }

    /// <summary>休息 2 有填的話，休息 1 也要有。</summary>
    public static bool Break2NeedsBreak1(TimeOnly? break1Start, TimeOnly? break2Start) => break2Start is not null && break1Start is null;
}
