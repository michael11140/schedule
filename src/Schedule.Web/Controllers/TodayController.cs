using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
    public bool HasTasks { get; init; }
    public string? Note { get; init; }
}

/// <summary>今日：某一天的工作分配表（誰上班、做什麼）、誰休息或請假、每日備註。首頁。不用登入。</summary>
public class TodayController(AppDbContext db, TimeProvider clock) : Controller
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
                return new TodayGroup($"{g.Key.CrewCode} 班　{s?.Name ?? g.Key.Shift}",
                    s is null ? null : $"{s.AttendStart:HH\\:mm}–{s.AttendEnd:HH\\:mm}", g.ToList());
            })
            .ToList();

        // 沒上班的人：依出勤狀態分組（休息、國定假日、請假）
        var notWorking = rows
            .Where(a => !working.Any(g => g.People.Contains(a)))
            .GroupBy(a => a.AttendanceCode)
            .Select(g => new TodayGroup(types.TryGetValue(g.Key, out var t) ? t.Name : g.Key, null, g.ToList()))
            .ToList();

        var (board, _) = await TasksController.BuildBoard(db, day);
        var note = await db.DailyNotes.FindAsync(day);

        return View(new TodayViewModel
        {
            Date = day, Today = today, Working = working, NotWorking = notWorking, Board = board, HasTasks = board.Any(g => g.People.Any(p => p.Bars.Count > 0)), Note = note?.Content,
            Setup = await SetupStatus.LoadAsync(db)
        });
    }
}
