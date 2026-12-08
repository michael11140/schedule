using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Controllers;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests.Db;

/// <summary>每日休息（T4.1）的資料庫測試：產生班表寫入預排、重產時調整過的天保留、刪出勤連休息一起刪、F3 時數不受休息影響。</summary>
public class DailyBreakDbTests : DbTest
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);

    // 未來的三天（產生班表只動今天以後的天）
    private static readonly DateOnly D1 = DateOnly.FromDateTime(DateTime.Today).AddDays(60);
    private static readonly DateOnly D2 = D1.AddDays(1);
    private static readonly DateOnly D3 = D1.AddDays(2);

    private sealed record Setup(Employee Emp, ShiftType Shift, Crew Crew, EmployeeCrew Period);

    private static ScheduleGenerator Generator(AppDbContext db) => new(db, TimeProvider.System, new AuditScope());

    /// <summary>一個假員工、一個有兩段休息（12:00–12:30、15:00–15:15）的假班別、每天上班的假班組。</summary>
    private static async Task<Setup> Arrange(AppDbContext db, ShiftType? shift = null)
    {
        var emp = TestData.AddEmployee(db);
        shift ??= TestData.AddShift(db);
        if (db.Entry(shift).State == EntityState.Detached) db.ShiftTypes.Add(shift);
        shift.Break1Start = T(12); shift.Break1End = T(12, 30);
        shift.Break2Start = T(15); shift.Break2End = T(15, 15);
        var crew = TestData.AddCrew(db);
        crew.Segments.Add(new CrewSegment { CrewCode = crew.Code, Seq = 1, Kind = Codes.SegmentKind.Work, Days = 7 });
        var period = new EmployeeCrew { EmpNo = emp.EmpNo, StartDate = D1.AddDays(-30), CrewCode = crew.Code, ShiftCode = shift.Code, CreatedAt = DateTime.UtcNow };
        db.EmployeeCrews.Add(period);
        await db.SaveChangesAsync();
        return new Setup(emp, shift, crew, period);
    }

    private static Task<List<DailyBreak>> BreaksOf(AppDbContext db, string emp, DateOnly day)
        => db.DailyBreaks.AsNoTracking().Where(b => b.EmpNo == emp && b.WorkDate == day).OrderBy(b => b.StartTime).ToListAsync();

    [DbFact]
    public async Task 產生班表後每人每天有預排休息()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D3, s.Emp.EmpNo);

        foreach (var d in new[] { D1, D2, D3 })
        {
            var rows = await BreaksOf(db, s.Emp.EmpNo, d);
            Assert.Equal([new BreakSlot(T(12), T(12, 30)), new BreakSlot(T(15), T(15, 15))],
                rows.Select(r => new BreakSlot(r.StartTime, r.EndTime)));
        }
    }

    [DbFact]
    public async Task 再產一次班表_沒調整的天休息不重複()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        var gen = Generator(db);
        await gen.GenerateAsync(D1, D3, s.Emp.EmpNo);
        await gen.GenerateAsync(D1, D3, s.Emp.EmpNo);
        Assert.Equal(2, (await BreaksOf(db, s.Emp.EmpNo, D2)).Count);
    }

    [DbFact]
    public async Task 重產時換班別_沒調整的天重寫_調整過的天保留出勤與休息()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D3, s.Emp.EmpNo);

        // D1 調整過：刪掉一段休息
        var removed = (await BreaksOf(db, s.Emp.EmpNo, D1))[1];
        db.DailyBreaks.Remove(await db.DailyBreaks.FindAsync(removed.Id) ?? throw new InvalidOperationException());
        await db.SaveChangesAsync();

        // 人員改上另一個班別（休息 10:00–10:15），重產班表
        var other = TestData.AddShift(db);
        other.Break1Start = T(10); other.Break1End = T(10, 15);
        s.Period.ShiftCode = other.Code;
        await db.SaveChangesAsync();
        await using var db2 = CreateContext();
        await Generator(db2).GenerateAsync(D1, D3, s.Emp.EmpNo);

        // D1 保留：還是原本的班別、少一段休息
        Assert.Equal(s.Shift.Code, (await db2.Attendances.AsNoTracking().FirstAsync(a => a.EmpNo == s.Emp.EmpNo && a.WorkDate == D1)).ShiftCode);
        Assert.Equal([new BreakSlot(T(12), T(12, 30))], (await BreaksOf(db2, s.Emp.EmpNo, D1)).Select(r => new BreakSlot(r.StartTime, r.EndTime)));
        // D2、D3 重寫：新班別、新休息
        foreach (var d in new[] { D2, D3 })
        {
            Assert.Equal(other.Code, (await db2.Attendances.AsNoTracking().FirstAsync(a => a.EmpNo == s.Emp.EmpNo && a.WorkDate == d)).ShiftCode);
            Assert.Equal([new BreakSlot(T(10), T(10, 15))], (await BreaksOf(db2, s.Emp.EmpNo, d)).Select(r => new BreakSlot(r.StartTime, r.EndTime)));
        }
    }

    [DbFact]
    public async Task 改班別休息時間_沒調整的天照新時間重寫_調整過的天保留()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D3, s.Emp.EmpNo);

        // D1 調整過：把第一段休息挪到 12:15
        var moved = await db.DailyBreaks.FirstAsync(b => b.EmpNo == s.Emp.EmpNo && b.WorkDate == D1 && b.StartTime == T(12));
        moved.StartTime = T(12, 15); moved.EndTime = T(12, 45);
        await db.SaveChangesAsync();

        var oldPlan = BreakPlan.FromShift(s.Shift);
        s.Shift.Break1Start = T(11); s.Shift.Break1End = T(11, 45);
        await db.SaveChangesAsync();
        var n = await Generator(db).RewriteShiftBreaksAsync(s.Shift, oldPlan);

        Assert.Equal(2, n);   // D2、D3
        Assert.Contains(await BreaksOf(db, s.Emp.EmpNo, D1), b => b.StartTime == T(12, 15));
        foreach (var d in new[] { D2, D3 })
            Assert.Equal([new BreakSlot(T(11), T(11, 45)), new BreakSlot(T(15), T(15, 15))],
                (await BreaksOf(db, s.Emp.EmpNo, d)).Select(r => new BreakSlot(r.StartTime, r.EndTime)));
    }

    [DbFact]
    public async Task 刪出勤時休息一起刪()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D3, s.Emp.EmpNo);
        Assert.Equal(6, await db.DailyBreaks.CountAsync(b => b.EmpNo == s.Emp.EmpNo));

        // 人員的班組期間提早結束 → D1～D3 規則算不出來，出勤被刪掉
        s.Period.EndDate = D1.AddDays(-1);
        await db.SaveChangesAsync();
        var summary = await Generator(db).GenerateAsync(D1, D3, s.Emp.EmpNo);

        Assert.Equal(3, summary.Deleted);
        Assert.Equal(0, await db.Attendances.CountAsync(a => a.EmpNo == s.Emp.EmpNo && a.WorkDate >= D1));
        Assert.Equal(0, await db.DailyBreaks.CountAsync(b => b.EmpNo == s.Emp.EmpNo));
        // 修改歷史有紀錄：branch A 合併後補跑（要檢查 daily_breaks 的 D 紀錄）
    }

    [DbFact]
    public async Task 休息不能重疊_資料庫排除條件擋下()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D1, s.Emp.EmpNo);
        db.DailyBreaks.Add(new DailyBreak { EmpNo = s.Emp.EmpNo, WorkDate = D1, StartTime = T(12, 15), EndTime = T(12, 45) });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("23P01", (ex.InnerException as Npgsql.PostgresException)?.SqlState);
    }

    [DbFact]
    public async Task 控制器_新增休息跟別的休息重疊會被擋_首尾相接可以()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D1, s.Emp.EmpNo);
        var c = ControllerFor(db);

        // 12:15–12:45 跟預排的 12:00–12:30 重疊
        Assert.IsType<RedirectToActionResult>(await c.Create(s.Emp.EmpNo, D1, T(12, 15), T(12, 45)));
        Assert.Equal(2, await db.DailyBreaks.CountAsync(b => b.EmpNo == s.Emp.EmpNo));
        Assert.NotNull(c.TempData["Error"]);

        // 12:30–13:00 首尾相接
        c.TempData.Clear();
        await c.Create(s.Emp.EmpNo, D1, T(12, 30), T(13));
        Assert.Equal(3, await db.DailyBreaks.CountAsync(b => b.EmpNo == s.Emp.EmpNo));
        Assert.Null(c.TempData["Error"]);
    }

    [DbFact]
    public async Task 控制器_超出時間範圍_超過四小時_非十五分鐘_都被擋()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D1, s.Emp.EmpNo);
        var c = ControllerFor(db);

        foreach (var (a, b) in new[] { (T(6), T(7)), (T(9), T(13, 15)), (T(9, 5), T(9, 30)), (T(9), T(9)) })
        {
            c.TempData.Clear();
            await c.Create(s.Emp.EmpNo, D1, a, b);
            Assert.NotNull(c.TempData["Error"]);
        }
        Assert.Equal(2, await db.DailyBreaks.CountAsync(x => x.EmpNo == s.Emp.EmpNo));
    }

    [DbFact]
    public async Task 控制器_改時間_刪除_恢復預排()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D1, s.Emp.EmpNo);
        var c = ControllerFor(db);

        var first = (await BreaksOf(db, s.Emp.EmpNo, D1))[0];
        await c.Update(first.Id, T(11), T(11, 30));
        Assert.True(BreakPlan.IsAdjusted(s.Shift, await BreaksOf(db, s.Emp.EmpNo, D1)));

        await c.Delete(first.Id);
        Assert.Single(await BreaksOf(db, s.Emp.EmpNo, D1));

        await c.Restore(s.Emp.EmpNo, D1);
        Assert.False(BreakPlan.IsAdjusted(s.Shift, await BreaksOf(db, s.Emp.EmpNo, D1)));
    }

    [DbFact]
    public async Task 分配表顯示_預排不算已調整_改過算已調整_沒休息會有提醒()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D1, s.Emp.EmpNo);

        async Task<PersonBreaks> Board()
        {
            var (groups, _) = await TasksController.BuildBoard(db, D1, new PassThroughLocalizer());
            return (await BreakBoard.LoadAsync(db, D1, groups))[s.Emp.EmpNo];
        }

        var planned = await Board();
        Assert.False(planned.Adjusted);
        Assert.Equal(2, planned.Blocks.Count);
        // 08:00–17:00，休息 12:00–12:30、15:00–15:15：12:30 起工作到 16:45 累計 4 小時才休滿 15 分鐘（不到 30）→ 提醒
        Assert.Equal(["12:30–16:45"], planned.Violations);

        // 第二段休息改成 30 分鐘 → 沒有提醒，但跟預排不同 → 已調整
        var second = await db.DailyBreaks.FirstAsync(b => b.EmpNo == s.Emp.EmpNo && b.StartTime == T(15));
        second.EndTime = T(15, 30);
        await db.SaveChangesAsync();
        var fixedUp = await Board();
        Assert.True(fixedUp.Adjusted);
        Assert.Empty(fixedUp.Violations);

        db.DailyBreaks.RemoveRange(await db.DailyBreaks.Where(b => b.EmpNo == s.Emp.EmpNo).ToListAsync());
        await db.SaveChangesAsync();
        var none = await Board();
        Assert.True(none.Adjusted);          // 全部刪掉算已調整
        Assert.Empty(none.Blocks);
        Assert.Equal(["08:00–12:00", "12:00–16:00"], none.Violations);
    }

    [DbFact]
    public async Task 控制器_休息日不能新增休息()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        var c = ControllerFor(db);
        // 沒有出勤資料的日子
        await c.Create(s.Emp.EmpNo, D1, T(12), T(12, 30));
        Assert.NotNull(c.TempData["Error"]);
    }

    /// <summary>F3：同一個人同一天休息不一樣時，請假時數、每日工時、每月加班統計都不變（這些計算都不讀每日休息）。</summary>
    [DbFact]
    public async Task F3_休息不同時_請假加班統計不變()
    {
        await using var db = CreateContext();
        var s = await Arrange(db);
        await Generator(db).GenerateAsync(D1, D1, s.Emp.EmpNo);
        var lt = new LeaveType { Code = "T" + Rnd, Name = "測試假" };
        db.LeaveTypes.Add(lt);
        db.Leaves.Add(new Leave { EmpNo = s.Emp.EmpNo, WorkDate = D1, LeaveCode = lt.Code, StartTime = T(9), EndTime = T(11) });
        db.Overtimes.Add(new Overtime { EmpNo = s.Emp.EmpNo, WorkDate = D1, StartTime = T(17), EndTime = T(19) });
        await db.SaveChangesAsync();

        async Task<(decimal Leave, decimal Day, decimal Fixed, decimal Registered, decimal Total)> Measure()
        {
            await using var q = CreateContext();
            var shifts = await q.ShiftTypes.ToDictionaryAsync(x => x.Code);
            var a = await q.Attendances.Include(x => x.Leaves).Include(x => x.Overtimes).FirstAsync(x => x.EmpNo == s.Emp.EmpNo && x.WorkDate == D1);
            var first = new DateOnly(D1.Year, D1.Month, 1);
            var last = first.AddMonths(1).AddDays(-1);
            var monthAtt = await q.Attendances.Where(x => x.EmpNo == s.Emp.EmpNo && x.WorkDate >= first && x.WorkDate <= last).ToListAsync();
            var monthOt = await q.Overtimes.Where(x => x.EmpNo == s.Emp.EmpNo && x.WorkDate >= first && x.WorkDate <= last).ToListAsync();
            var m = OvertimeCalculator.MonthTotals(monthAtt, monthOt, shifts)[s.Emp.EmpNo];
            var shift = shifts[a.ShiftCode!];
            return (LeaveCalculator.Hours(shift, a.Leaves[0].StartTime, a.Leaves[0].EndTime),
                OvertimeCalculator.DayHours(a, shifts, a.Overtimes, a.Leaves).Hours, m.Fixed, m.Registered, m.Total);
        }

        var before = await Measure();

        // 把休息改得很不一樣：刪一段、另一段移到請假時段裡
        var rows = await db.DailyBreaks.Where(b => b.EmpNo == s.Emp.EmpNo && b.WorkDate == D1).OrderBy(b => b.StartTime).ToListAsync();
        db.DailyBreaks.Remove(rows[1]);
        rows[0].StartTime = T(9, 30); rows[0].EndTime = T(10, 30);
        await db.SaveChangesAsync();

        Assert.Equal(before, await Measure());
    }

    private BreaksController ControllerFor(AppDbContext db)
    {
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        return new BreaksController(db, new PassThroughLocalizer<Schedule.Web.SharedResource>())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(http, new NullTempDataProvider())
        };
    }

    private sealed class NullTempDataProvider : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(Microsoft.AspNetCore.Http.HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(Microsoft.AspNetCore.Http.HttpContext context, IDictionary<string, object> values) { }
    }
}
