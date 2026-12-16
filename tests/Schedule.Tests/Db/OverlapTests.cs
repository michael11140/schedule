using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests.Db;

/// <summary>加班、請假「同一人時段不能重疊」：存檔前檢查（OverlapChecker）與資料庫排除條件（23P01）。</summary>
public class OverlapTests : DbTest
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);
    private static readonly DateOnly Day = new(2026, 1, 5);

    private static Overtime Ot(string emp, DateOnly date, TimeOnly s, TimeOnly e) =>
        TestOvertime.Make(emp, date, s, e);

    private static Leave Lv(string emp, DateOnly date, TimeOnly s, TimeOnly e) =>
        new() { EmpNo = emp, WorkDate = date, LeaveCode = Codes.Attendance.Leave, StartTime = s, EndTime = e };

    /// <summary>某人連續三天（前一天、當天、隔天）的出勤。</summary>
    private static async Task<Employee> SeedAsync(AppDbContext db, string name = "小明")
    {
        var emp = TestData.AddEmployee(db, name: name);
        var shift = TestData.AddShift(db);
        var crew = TestData.AddCrew(db);
        foreach (var d in new[] { Day.AddDays(-1), Day, Day.AddDays(1) })
            TestData.AddAttendance(db, emp, crew, shift, d);
        await db.SaveChangesAsync();
        return emp;
    }

    [DbFact]
    public async Task 加班_直接insert重疊資料被資料庫擋下()
    {
        await using var db = CreateContext();
        var emp = await SeedAsync(db);
        db.Overtimes.Add(Ot(emp.EmpNo, Day, T(18), T(20)));
        await db.SaveChangesAsync();

        db.Overtimes.Add(Ot(emp.EmpNo, Day, T(19), T(21)));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.True(OverlapChecker.IsOverlapViolation(ex));
    }

    [DbFact]
    public async Task 加班_首尾相接可以存()
    {
        await using var db = CreateContext();
        var emp = await SeedAsync(db);
        db.Overtimes.Add(Ot(emp.EmpNo, Day, T(18), T(20)));
        db.Overtimes.Add(Ot(emp.EmpNo, Day, T(20), T(22)));
        await db.SaveChangesAsync();

        Assert.Null(await OverlapChecker.FindOvertime(db, emp.EmpNo, Day, T(22), Day, T(23)));
    }

    [DbFact]
    public async Task 請假_直接insert重疊資料被資料庫擋下()
    {
        await using var db = CreateContext();
        var emp = await SeedAsync(db);
        db.Leaves.Add(Lv(emp.EmpNo, Day, T(9), T(12)));
        await db.SaveChangesAsync();

        db.Leaves.Add(Lv(emp.EmpNo, Day, T(11), T(13)));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.True(OverlapChecker.IsOverlapViolation(ex));
    }

    [DbFact]
    public async Task 檢查_找得到重疊的那一筆_訊息帶人名和時段()
    {
        await using var db = CreateContext();
        var emp = await SeedAsync(db);
        db.Overtimes.Add(Ot(emp.EmpNo, Day, T(18), T(20)));
        await db.SaveChangesAsync();

        var hit = await OverlapChecker.FindOvertime(db, emp.EmpNo, Day, T(19), Day, T(21));
        Assert.NotNull(hit);
        var L = new PassThroughLocalizer();
        Assert.Equal("跟小明已登記的加班 18:00–20:00 重疊", OverlapChecker.Message(L, "小明", Day, hit!));
    }

    [DbFact]
    public async Task 檢查_修改自己不算重疊()
    {
        await using var db = CreateContext();
        var emp = await SeedAsync(db);
        var ot = Ot(emp.EmpNo, Day, T(18), T(20));
        db.Overtimes.Add(ot);
        await db.SaveChangesAsync();

        Assert.NotNull(await OverlapChecker.FindOvertime(db, emp.EmpNo, Day, T(19), Day, T(21)));
        Assert.Null(await OverlapChecker.FindOvertime(db, emp.EmpNo, Day, T(19), Day, T(21), ot.Id));
    }

    [DbFact]
    public async Task 檢查_前一天跨夜的加班延到隔天凌晨()
    {
        await using var db = CreateContext();
        var emp = await SeedAsync(db);
        db.Overtimes.Add(Ot(emp.EmpNo, Day, T(22), T(2)));
        await db.SaveChangesAsync();

        // 隔天凌晨 01:00–03:00 撞到前一天跨夜的 22:00–02:00
        Assert.NotNull(await OverlapChecker.FindOvertime(db, emp.EmpNo, Day.AddDays(1), T(1), Day.AddDays(1), T(3)));
        Assert.Null(await OverlapChecker.FindOvertime(db, emp.EmpNo, Day.AddDays(1), T(2), Day.AddDays(1), T(4)));
    }

    [DbFact]
    public async Task 檢查_不同人不算重疊()
    {
        await using var db = CreateContext();
        var a = await SeedAsync(db, "小明");
        var b = await SeedAsync(db, "小華");
        db.Overtimes.Add(Ot(a.EmpNo, Day, T(18), T(20)));
        await db.SaveChangesAsync();

        Assert.Null(await OverlapChecker.FindOvertime(db, b.EmpNo, Day, T(18), Day, T(20)));
    }

    [DbFact]
    public async Task 檢查_請假重疊()
    {
        await using var db = CreateContext();
        var emp = await SeedAsync(db);
        var lv = Lv(emp.EmpNo, Day, T(9), T(12));
        db.Leaves.Add(lv);
        await db.SaveChangesAsync();

        Assert.NotNull(await OverlapChecker.FindLeave(db, emp.EmpNo, Day, T(11), T(13)));
        Assert.Null(await OverlapChecker.FindLeave(db, emp.EmpNo, Day, T(12), T(13)));
        Assert.Null(await OverlapChecker.FindLeave(db, emp.EmpNo, Day, T(11), T(13), lv.Id));
    }
}
