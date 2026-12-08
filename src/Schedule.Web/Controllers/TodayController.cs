using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Controllers;

public record TodayGroup(string Title, string? Time, List<Attendance> People);

public class TodayViewModel
{
    public DateOnly Date { get; init; }
    public DateOnly Today { get; init; }
    public List<TodayGroup> Working { get; init; } = [];
    public List<TodayGroup> NotWorking { get; init; } = [];
    public SetupStatus Setup { get; init; } = new(true, true, true, 0, false);
    /// <summary>這天的工作分配表（和工作分配頁同一張：每人一直行、每小時一橫列）。</summary>
    public List<TaskShiftGroup> Board { get; init; } = [];
    /// <summary>每個人這天的每日休息（工號 → 休息塊、已調整、違反提醒），畫在分配表上。</summary>
    public IReadOnlyDictionary<string, PersonBreaks> Breaks { get; init; } = new Dictionary<string, PersonBreaks>();
    public bool HasTasks { get; init; }
    public string? Note { get; init; }
    public DateTime? NoteUpdatedAt { get; init; }
    /// <summary>沒有出現在表上的工作（指派的人這天已經沒上班，例如後來改成請假）。登入時列出來讓人修正。</summary>
    public List<(WorkTask Task, string Label, string People)> Orphans { get; init; } = [];
}

/// <summary>
/// 工作分配（首頁，原本的「今日」頁合併進來；功能列叫「工作分配」，程式名稱沿用 Today）：某一天的工作分配表（誰上班、做什麼）、誰休息或請假、每日備註。
/// 不用登入就看得到；登入時分配表可以新增、拖曳、修改，每日備註可以編輯（新增修改的動作在 TasksController）。
/// </summary>
public class TodayController(AppDbContext db, TimeProvider clock, IStringLocalizer<SharedResource> L) : Controller
{
    public async Task<IActionResult> Index(DateOnly? date)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var day = date ?? today;

        var rows = await db.Attendances
            .Where(a => a.WorkDate == day)
            .Include(a => a.Employee)
            .OrderBy(a => a.EmpNo)
            .ToListAsync();
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var types = await db.AttendanceTypes.ToDictionaryAsync(t => t.Code);

        // 上班的人：依班組＋班別時段分組（X 班 日班 07:20–19:20）
        var working = rows
            .Where(a => a.ShiftCode != null && types.TryGetValue(a.AttendanceCode, out var t) && t.IsWorking)
            .GroupBy(a => (a.CrewCode, Shift: a.ShiftCode!))
            .OrderBy(g => shifts.TryGetValue(g.Key.Shift, out var s) ? s.AttendStart : TimeOnly.MinValue)
            .ThenBy(g => g.Key.CrewCode)
            .Select(g =>
            {
                shifts.TryGetValue(g.Key.Shift, out var s);
                return new TodayGroup(L["{0} 班　{1}", g.Key.CrewCode, LocalizedName.Of(s, g.Key.Shift)].Value,
                    s is null ? null : $"{s.AttendStart:HH\\:mm}–{s.AttendEnd:HH\\:mm}", g.ToList());
            })
            .ToList();

        // 沒上班的人：依出勤狀態分組（休息、國定假日、請假）
        var notWorking = rows
            .Where(a => !working.Any(g => g.People.Contains(a)))
            .GroupBy(a => a.AttendanceCode)
            .Select(g => new TodayGroup(types.TryGetValue(g.Key, out var t) ? LocalizedName.Of(t) : g.Key, null, g.ToList()))
            .ToList();

        var (board, orphans) = await TasksController.BuildBoard(db, day, L);
        var breaks = await BreakBoard.LoadAsync(db, day, board);
        var note = await db.DailyNotes.FindAsync(day);

        return View(new TodayViewModel
        {
            Date = day, Today = today, Working = working, NotWorking = notWorking, Board = board, Breaks = breaks, HasTasks = board.Any(g => g.People.Any(p => p.Bars.Count > 0)), Note = note?.Content, NoteUpdatedAt = note?.UpdatedAt, Orphans = orphans,
            Setup = await SetupStatus.LoadAsync(db)
        });
    }
}
