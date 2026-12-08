using Microsoft.Extensions.Localization;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>班組輪班規則的驗證（純函式；Controller 把結果轉成欄位下方的錯誤訊息）。</summary>
public static class CrewRules
{
    /// <summary>檢查結果：Field 是出錯的欄位名（RuleType、Segments、AnchorDate），Message 已依介面語言翻譯。</summary>
    public record Problem(string Field, string Message);

    public static List<Problem> Validate(IStringLocalizer L, string ruleType, IReadOnlyList<(string Kind, int Days)> segments, DateOnly? anchorDate)
    {
        var list = new List<Problem>();
        if (ruleType != Codes.RuleType.Cycle && ruleType != Codes.RuleType.Weekly)
            list.Add(new("RuleType", L["請選規則"].Value));
        if (segments.Count == 0)
            list.Add(new("Segments", L["至少要有一段"].Value));
        if (segments.Any(s => s.Days is < 1 or > 60))
            list.Add(new("Segments", L["每段天數要在 1～60 天"].Value));
        if (segments.Any(s => s.Kind != Codes.SegmentKind.Work && s.Kind != Codes.SegmentKind.Off))
            list.Add(new("Segments", L["每段要選上班或休假"].Value));
        if (!segments.Any(s => s.Kind == Codes.SegmentKind.Work))
            list.Add(new("Segments", L["至少要有一段上班"].Value));
        if (ruleType == Codes.RuleType.Weekly && segments.Sum(s => s.Days) != 7)
            list.Add(new("Segments", L["照星期排：從星期一算起，各段天數加起來要剛好 7 天"].Value));
        if (ruleType == Codes.RuleType.Cycle && anchorDate is null)
            list.Add(new("AnchorDate", L["週期輪班要有起算日"].Value));
        return list;
    }
}
