using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;

namespace Schedule.Web.Services;

/// <summary>第一次使用的進度：決定要不要顯示步驟引導、下一步是哪一步。</summary>
public record SetupStatus(bool HasAdmin, bool HasShifts, bool HasCrews, int Employees, bool HasSchedule)
{
    public bool IsComplete => HasAdmin && HasShifts && HasCrews && Employees > 0 && HasSchedule;

    /// <summary>還沒設定完時，下一個要去設定的畫面（Area, Controller, Action）。</summary>
    public (string Area, string Controller, string Action) NextTarget =>
        !HasAdmin ? ("", "Account", "Setup")
        : !HasShifts ? ("Admin", "Shifts", "Index")
        : !HasCrews ? ("Admin", "Crews", "Index")
        : Employees == 0 ? ("Admin", "Employees", "Index")
        : ("Admin", "Generate", "Index");

    public static async Task<SetupStatus> LoadAsync(AppDbContext db) => new(
        await db.Users.AnyAsync(),
        await db.ShiftTypes.AnyAsync(s => s.IsActive),
        await db.Crews.AnyAsync(c => c.IsActive),
        await db.Employees.CountAsync(e => e.IsActive),
        await db.Attendances.AnyAsync());
}
