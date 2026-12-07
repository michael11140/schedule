using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;

namespace Schedule.Web.Services;

public record GenerateSummary(DateOnly From, DateOnly To, int Inserted, int Updated, int Deleted);

/// <summary>產生班表：讀規則 → SchedulePlanner 計算 → 寫回 attendances。</summary>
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

        var planned = SchedulePlanner.Plan(periods, crews, from, to, holidays, offOnHolidays);
        var merge = SchedulePlanner.Merge(planned, existing, empNos, from, to, today);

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
        db.Attendances.RemoveRange(merge.Deletes);
        if (merge.Inserts.Count + merge.Updates.Count + merge.Deletes.Count > 0)
            db.AuditLogs.Add(AuditDiff.GenerateSummary(audit.UserName, from, to, merge.Inserts.Count, merge.Updates.Count, merge.Deletes.Count));
        await db.SaveChangesAsync();

        return new GenerateSummary(from, to, merge.Inserts.Count, merge.Updates.Count, merge.Deletes.Count);
    }
}
