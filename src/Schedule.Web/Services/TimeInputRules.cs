namespace Schedule.Web.Services;

/// <summary>開始、結束時間欄位的驗證規則（純函式；Controller 把結果轉成欄位下方的錯誤訊息）。</summary>
public static class TimeInputRules
{
    public enum Problem { StartNotOnStep, EndNotOnStep, StartEqualsEnd }

    /// <summary>分鐘要是 step 的倍數（秒要是 0）。</summary>
    public static bool OnStep(TimeOnly t, int step) => t.Minute % step == 0 && t.Second == 0;

    /// <summary>
    /// 檢查一對開始、結束：分鐘要以 step 分鐘為單位；開始不能等於結束（allowSame 時不檢查）。
    /// 結束早於開始＝跨午夜，不是錯誤。沒填的欄位不檢查（必填另外驗）。
    /// </summary>
    public static List<Problem> Check(TimeOnly? start, TimeOnly? end, int step, bool allowSame = false)
    {
        var list = new List<Problem>();
        if (start is { } s && !OnStep(s, step)) list.Add(Problem.StartNotOnStep);
        if (end is { } e && !OnStep(e, step)) list.Add(Problem.EndNotOnStep);
        if (!allowSame && start is { } s0 && end is { } e0 && s0 == e0) list.Add(Problem.StartEqualsEnd);
        return list;
    }
}
