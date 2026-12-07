using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

public record GenerateSummary(DateOnly From, DateOnly To, int Inserted, int Updated, int Deleted);

/// <summary>
/// 產生班表：讀規則 → SchedulePlanner 計算 → 寫回 attendances，並照班別為每筆出勤寫入預排的每日休息（daily_breaks）。
/// 調整過休息的天（BreakPlan.IsAdjusted）整天保留；刪出勤前先明確刪該天休息（外鍵是 Restrict）。
/// 逐筆寫入不記修改歷史（IAuditScope.Suppress），改寫一筆摘要。
/// </summary>
public class ScheduleGenerator(AppDbContext db, TimeProvider clock, IAuditScope audit)
{
    /// <summary>從 startMonth 的 1 號起，產生 months 個月。</summary>
    public async Task<GenerateSummary> GenerateMonthsAsync(DateOnly startMonth, int months = 2, string? onlyEmpNo = null)
    {
        var from = new DateOnly(startMonth.Year, startMonth.Month, 1);
        var to = from.AddMonths(months).AddDays(-1);
        return await GenerateAsync(from, to, onlyEmpNo);
    }

    /// <summary>
    /// 國定假日是絕對的：重算這些日子（沒給就是所有國定假日）已經產生的班表，今天以前也算；手動改過的不動。
    /// 回傳有變動的人天數。新增、刪除國定假日，或改了班別的「國定假日要出勤」時用。
    /// </summary>
    public async Task<int> RegenerateDaysAsync(IEnumerable<DateOnly>? days = null)
    {
        var dates = days?.ToList() ?? await db.Holidays.Select(h => h.HolidayDate).ToListAsync();
        var scheduled = await db.Attendances.Where(a => dates.Contains(a.WorkDate)).Select(a => a.WorkDate).Distinct().ToListAsync();
        var changed = 0;
        foreach (var d in scheduled.Order())
        {
            var s = await GenerateAsync(d, d, includePast: true);
            changed += s.Inserted + s.Updated + s.Deleted;
        }
        return changed;
    }

    /// <param name="includePast">true 時今天以前的日子也重算（國定假日是絕對的，新增、刪除國定假日時用）；手動改過的仍然不動。</param>
    public async Task<GenerateSummary> GenerateAsync(DateOnly from, DateOnly to, string? onlyEmpNo = null, bool includePast = false)
    {
        var today = includePast ? DateOnly.MinValue : DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

        var crews = await db.Crews.Include(c => c.Segments).ToDictionaryAsync(c => c.Code);
        var holidays = await db.HolidayDatesAsync(from, to);
        var offOnHolidays = (await db.ShiftTypes.Where(s => !s.WorksOnHolidays).Select(s => s.Code).ToListAsync()).ToHashSet();

        var periodQuery = db.EmployeeCrews
            .Where(p => p.Employee!.IsActive && p.StartDate <= to && (p.EndDate == null || p.EndDate >= from));
        if (onlyEmpNo is not null) periodQuery = periodQuery.Where(p => p.EmpNo == onlyEmpNo);
        var periods = await periodQuery.ToListAsync();

        var empQuery = db.Employees.Where(e => e.IsActive);
        if (onlyEmpNo is not null) empQuery = empQuery.Where(e => e.EmpNo == onlyEmpNo);
        var empNos = await empQuery.Select(e => e.EmpNo).ToListAsync();

        var existingQuery = db.Attendances.Where(a => a.WorkDate >= from && a.WorkDate <= to);
        if (onlyEmpNo is not null) existingQuery = existingQuery.Where(a => a.EmpNo == onlyEmpNo);
        var existing = await existingQuery.ToListAsync();

        // 每日休息調整過的天（跟班別預排不同）整天保留：不更新、不刪除出勤，也不重寫休息
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var breakQuery = db.DailyBreaks.Where(b => b.WorkDate >= from && b.WorkDate <= to);
        if (onlyEmpNo is not null) breakQuery = breakQuery.Where(b => b.EmpNo == onlyEmpNo);
        var breaks = (await breakQuery.ToListAsync()).ToLookup(b => (b.EmpNo, b.WorkDate));
        var adjusted = existing
            .Where(a => BreakPlan.IsAdjusted(a.ShiftCode is { } c && shifts.TryGetValue(c, out var sh) ? sh : null, breaks[(a.EmpNo, a.WorkDate)]))
            .Select(a => (a.EmpNo, a.WorkDate))
            .ToHashSet();

        var planned = SchedulePlanner.Plan(periods, crews, from, to, holidays, offOnHolidays)
            .Where(p => !adjusted.Contains((p.EmpNo, p.Date))).ToList();
        var merge = SchedulePlanner.Merge(planned, existing.Where(a => !adjusted.Contains((a.EmpNo, a.WorkDate))), empNos, from, to, today);

        // 有加班或請假紀錄的日子不刪，免得紀錄跟著消失（資料庫也會擋）
        if (merge.Deletes.Count > 0)
        {
            var keep = (await db.Overtimes.Where(o => o.WorkDate >= from && o.WorkDate <= to)
                    .Select(o => new { o.EmpNo, o.WorkDate }).ToListAsync())
                .Concat(await db.Leaves.Where(l => l.WorkDate >= from && l.WorkDate <= to)
                    .Select(l => new { l.EmpNo, l.WorkDate }).ToListAsync())
                .Select(k => (k.EmpNo, k.WorkDate))
                .ToHashSet();
            merge.Deletes.RemoveAll(a => keep.Contains((a.EmpNo, a.WorkDate)));
        }

        var now = DateTime.UtcNow;
        foreach (var a in merge.Inserts) { a.CreatedAt = now; a.UpdatedAt = now; }
        foreach (var a in merge.Updates) a.UpdatedAt = now;

        using var _ = audit.Suppress();   // 逐筆不記，改寫一筆摘要（同一次儲存）
        db.Attendances.AddRange(merge.Inserts);
        // 刪出勤前先刪該天的休息（外鍵是 Restrict，要先刪子資料，EF 才不會判成切斷必要關聯）
        db.DailyBreaks.RemoveRange(merge.Deletes.SelectMany(a => breaks[(a.EmpNo, a.WorkDate)]));
        db.Attendances.RemoveRange(merge.Deletes);
        if (merge.Inserts.Count + merge.Updates.Count + merge.Deletes.Count > 0)
            db.AuditLogs.Add(AuditDiff.GenerateSummary(audit.UserName, from, to, merge.Inserts.Count, merge.Updates.Count, merge.Deletes.Count));

        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        await db.SaveChangesAsync();

        // 新增、換班別的天：舊的預排休息換成新班別的預排（批次寫入，不逐筆記修改歷史）
        var stale = merge.Updates.SelectMany(a => breaks[(a.EmpNo, a.WorkDate)]).ToList();
        var fresh = merge.Inserts.Concat(merge.Updates)
            .SelectMany(a => PlanRows(a, a.ShiftCode is { } c && shifts.TryGetValue(c, out var sh) ? sh : null, now))
            .ToList();
        await ReplaceBreaksAsync(stale, fresh);
        if (tx is not null) await tx.CommitAsync();

        return new GenerateSummary(from, to, merge.Inserts.Count, merge.Updates.Count, merge.Deletes.Count);
    }

    /// <summary>
    /// 班別的休息時間改了：還沒調整過（跟改之前的預排一樣）的今天以後的天，照新班別重寫休息；調整過的天保留。
    /// oldPlan 是改之前的預排（BreakPlan.FromShift 在改班別之前算）。回傳重寫的人天數。
    /// </summary>
    public async Task<int> RewriteShiftBreaksAsync(ShiftType shift, IReadOnlyList<BreakSlot> oldPlan)
    {
        var newPlan = BreakPlan.FromShift(shift);
        if (!BreakPlan.IsAdjusted(oldPlan, newPlan)) return 0;
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var days = (await db.Attendances.Where(a => a.ShiftCode == shift.Code && a.WorkDate >= today)
                .Include(a => a.Breaks).ToListAsync())
            .Where(a => !BreakPlan.IsAdjusted(oldPlan, a.Breaks))
            .ToList();
        var now = DateTime.UtcNow;
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        await ReplaceBreaksAsync(days.SelectMany(a => a.Breaks).ToList(), days.SelectMany(a => PlanRows(a, shift, now)).ToList());
        if (tx is not null) await tx.CommitAsync();
        return days.Count;
    }

    private static IEnumerable<DailyBreak> PlanRows(Attendance a, ShiftType? shift, DateTime now)
        => BreakPlan.FromShift(shift).Select(b => new DailyBreak
        {
            EmpNo = a.EmpNo, WorkDate = a.WorkDate, StartTime = b.Start, EndTime = b.End, CreatedAt = now, UpdatedAt = now
        });

    /// <summary>先刪舊的再加新的（分兩次存：資料庫的排除條件是逐筆檢查，新舊同時存在會互相撞），不逐筆記修改歷史。</summary>
    private async Task ReplaceBreaksAsync(List<DailyBreak> stale, List<DailyBreak> fresh)
    {
        using var _ = audit.Suppress();
        if (stale.Count > 0)
        {
            db.DailyBreaks.RemoveRange(stale);
            await db.SaveChangesAsync();
        }
        if (fresh.Count > 0)
        {
            db.DailyBreaks.AddRange(fresh);
            await db.SaveChangesAsync();
        }
    }
}
