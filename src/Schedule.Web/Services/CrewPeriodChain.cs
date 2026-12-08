using Microsoft.Extensions.Localization;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>
/// 一個人的班組期間是一串接在一起的區間（上一段結束在下一段開始的前一天）。
/// 修改、刪除歷史期間時用這裡的規則，保持前後接得起來、不重疊。
/// </summary>
public static class CrewPeriodChain
{
    private static string D(DateOnly d) => d.ToString("yyyy'/'MM'/'dd");

    /// <summary>上一段（開始日比 target 早的最後一段）。</summary>
    public static EmployeeCrew? Previous(IEnumerable<EmployeeCrew> periods, EmployeeCrew target) =>
        periods.Where(p => p.StartDate < target.StartDate).MaxBy(p => p.StartDate);

    /// <summary>下一段（開始日比 target 晚的第一段）。</summary>
    public static EmployeeCrew? Next(IEnumerable<EmployeeCrew> periods, EmployeeCrew target) =>
        periods.Where(p => p.StartDate > target.StartDate).MinBy(p => p.StartDate);

    /// <summary>target 的開始日改成 newStart 可不可以：要在上一段的開始日之後、下一段的開始日之前。可以回傳 null。</summary>
    public static string? CheckNewStart(IStringLocalizer L, IReadOnlyList<EmployeeCrew> periods, EmployeeCrew target, DateOnly newStart)
    {
        if (Previous(periods, target) is { } prev && newStart <= prev.StartDate)
            return L["開始日要在上一段的開始日 {0} 之後；要整段拿掉請用「刪除」", D(prev.StartDate)].Value;
        if (Next(periods, target) is { } next && newStart >= next.StartDate)
            return L["開始日要在下一段的開始日 {0} 之前", D(next.StartDate)].Value;
        if (target.EndDate is { } end && newStart > end)
            return L["開始日不能晚於這段的結束日 {0}", D(end)].Value;
        return null;
    }

    /// <summary>
    /// 改開始日：上一段原本接在 target 前一天結束的話，跟著改成結束在新開始日的前一天。
    /// 回傳被調整的上一段（沒有就 null）。target 本身的開始日由呼叫的人換（它是主鍵，要刪掉再新增）。
    /// </summary>
    public static EmployeeCrew? MoveStart(IReadOnlyList<EmployeeCrew> periods, EmployeeCrew target, DateOnly newStart)
    {
        if (Previous(periods, target) is { } prev && prev.EndDate == target.StartDate.AddDays(-1))
        {
            prev.EndDate = newStart.AddDays(-1);
            return prev;
        }
        return null;
    }

    /// <summary>
    /// 刪除 target 前：上一段原本接在 target 前一天結束的話，延長到 target 的結束日（target 是最後一段就變成「至今」），
    /// 等於把這次調班復原。回傳被延長的上一段（沒有就 null）。
    /// </summary>
    public static EmployeeCrew? ExtendPreviousOver(IReadOnlyList<EmployeeCrew> periods, EmployeeCrew target)
    {
        if (Previous(periods, target) is { } prev && prev.EndDate == target.StartDate.AddDays(-1))
        {
            prev.EndDate = target.EndDate;
            return prev;
        }
        return null;
    }
}
