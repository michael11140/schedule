using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Npgsql;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>
/// 加班、請假「同一人時段不能重疊」的存檔前檢查（資料庫另有排除條件擋併發）。
/// 前一天的跨夜時段可能延到今天、今天的跨夜時段可能延到隔天，所以從前一天找到隔一天。
/// </summary>
public static class OverlapChecker
{
    /// <summary>和「開始日期＋開始時間 ～ 結束日期＋結束時間」重疊的、這個人已登記的加班；沒有回傳 null。editingId＝修改時排除自己。</summary>
    public static async Task<Overtime?> FindOvertime(AppDbContext db, string empNo, DateOnly startDate,
        TimeOnly start, DateOnly endDate, TimeOnly end, int? editingId = null)
    {
        var near = await db.Overtimes.AsNoTracking()
            .Where(o => o.EmpNo == empNo && o.StartDate <= endDate && o.EndDate >= startDate)
            .ToListAsync();
        var (s, e) = TimeRange.Span(startDate, start, endDate, end);
        return near.OrderBy(o => o.StartDate).ThenBy(o => o.StartTime)
            .FirstOrDefault(o => o.Id != editingId
                && TimeRange.Overlaps(s, e, o.StartDate.ToDateTime(o.StartTime), o.EndDate.ToDateTime(o.EndTime)));
    }

    /// <summary>和 date 這天的 start～end 重疊的、這個人已登記的請假；沒有回傳 null。editingId＝修改時排除自己。</summary>
    public static async Task<Leave?> FindLeave(AppDbContext db, string empNo, DateOnly date,
        TimeOnly start, TimeOnly end, int? editingId = null)
    {
        var from = date.AddDays(-1);
        var to = date.AddDays(1);
        var near = await db.Leaves.AsNoTracking()
            .Where(l => l.EmpNo == empNo && l.WorkDate >= from && l.WorkDate <= to)
            .ToListAsync();
        return near.OrderBy(l => l.WorkDate).ThenBy(l => l.StartTime)
            .FirstOrDefault(l => l.Id != editingId && TimeRange.Overlaps(date, start, end, l.WorkDate, l.StartTime, l.EndTime));
    }

    /// <summary>訊息：「跟小明已登記的加班 18:00–20:00 重疊」；撞到的不是同一天時，時間前面加日期。</summary>
    public static string Message(IStringLocalizer L, string name, bool isLeave, DateOnly checkedDate,
        DateOnly otherDate, TimeOnly otherStart, TimeOnly otherEnd)
    {
        var range = TimeRange.Text(otherStart, otherEnd);
        if (otherDate != checkedDate) range = $"{DateText.ShortDate(otherDate)} {range}";
        return L["跟{0}已登記的{1} {2} 重疊", name, isLeave ? L["請假"].Value : L["加班"].Value, range].Value;
    }

    /// <summary>撞到的加班：跨日的帶開始、結束日期；同一天但不是檢查的那天，時間前面加日期。</summary>
    public static string Message(IStringLocalizer L, string name, DateOnly checkedDate, Overtime o)
    {
        var range = TimeRange.Text(o.StartDate, o.StartTime, o.EndDate, o.EndTime);
        if (o.StartDate == o.EndDate && o.StartDate != checkedDate) range = $"{DateText.ShortDate(o.StartDate)} {range}";
        return L["跟{0}已登記的{1} {2} 重疊", name, L["加班"].Value, range].Value;
    }

    public static string Message(IStringLocalizer L, string name, DateOnly checkedDate, Leave l) =>
        Message(L, name, true, checkedDate, l.WorkDate, l.StartTime, l.EndTime);

    /// <summary>併發時資料庫的排除條件擋下來（Postgres 23P01）。</summary>
    public static bool IsOverlapViolation(Exception ex) =>
        ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation } };
}
