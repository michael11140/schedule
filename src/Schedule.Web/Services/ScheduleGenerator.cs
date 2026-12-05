using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;

namespace Schedule.Web.Services;

public record GenerateSummary(DateOnly From, DateOnly To, int Inserted, int Updated, int Deleted);

/// <summary>產生班表：讀規則 → SchedulePlanner 計算 → 寫回 attendances。</summary>
public class ScheduleGenerator(AppDbContext db, TimeProvider clock)
{
    /// <summary>從 startMonth 的 1 號起，產生 months 個月。</summary>
    public async Task<GenerateSummary> GenerateMonthsAsync(DateOnly startMonth, int months = 2, string? onlyEmpNo = null)
    {
        var from = new DateOnly(startMonth.Year, startMonth.Month, 1);
        var to = from.AddMonths(months).AddDays(-1);
        return await GenerateAsync(from, to, onlyEmpNo);
    }

    public async Task<GenerateSummary> GenerateAsync(DateOnly from, DateOnly to, string? onlyEmpNo = null)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

        var crews = await db.Crews.Include(c => c.Segments).ToDictionaryAsync(c => c.Code);
        var holidays = await db.Holidays.Where(h => h.HolidayDate >= from && h.HolidayDate <= to)
            .ToDictionaryAsync(h => h.HolidayDate, h => h.Kind);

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

        var planned = SchedulePlanner.Plan(periods, crews, from, to, holidays);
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

        db.Attendances.AddRange(merge.Inserts);
        db.Attendances.RemoveRange(merge.Deletes);
        await db.SaveChangesAsync();

        return new GenerateSummary(from, to, merge.Inserts.Count, merge.Updates.Count, merge.Deletes.Count);
    }
}
