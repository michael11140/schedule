using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests.Db;

public class AuditInterceptorDbTests : DbTest
{
    private readonly AuditScope _scope;
    private readonly string _user;
    private static readonly DateOnly Day = new(2030, 1, 7);

    public AuditInterceptorDbTests()
    {
        _user = "u" + Rnd.ToLowerInvariant();
        CurrentUser = _user;
        _scope = new AuditScope(() => CurrentUser);
        Interceptors.Add(new AuditInterceptor(_scope));
    }

    private async Task<List<AuditLog>> LogsAsync(string? table = null)
    {
        await using var db = CreateContext();
        var q = db.AuditLogs.AsNoTracking().Where(a => a.Username == _user);
        if (table is not null) q = q.Where(a => a.TableName == table);
        return await q.OrderBy(a => a.Id).ToListAsync();
    }

    private static string[] Keys(string? json) =>
        JsonDocument.Parse(json!).RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray();

    /// <summary>員工＋班組＋班別＋當天出勤，回傳員工工號。</summary>
    private async Task<string> SeedAttendanceAsync()
    {
        await using var db = CreateContext();
        var emp = TestData.AddEmployee(db);
        var shift = TestData.AddShift(db);
        var crew = TestData.AddCrew(db);
        TestData.AddAttendance(db, emp, crew, shift, Day);
        await db.SaveChangesAsync();
        return emp.EmpNo;
    }

    private async Task<Overtime> AddOvertimeAsync(string empNo)
    {
        await using var db = CreateContext();
        var ot = new Overtime { EmpNo = empNo, WorkDate = Day, StartTime = new TimeOnly(18, 0), EndTime = new TimeOnly(20, 0) };
        db.Overtimes.Add(ot);
        await db.SaveChangesAsync();
        return ot;
    }

    [DbFact]
    public async Task 新增加班_一筆C_主鍵是新id_帳號正確()
    {
        var empNo = await SeedAttendanceAsync();
        var ot = await AddOvertimeAsync(empNo);

        var logs = await LogsAsync("overtimes");
        var log = Assert.Single(logs);
        Assert.Equal("C", log.Action);
        Assert.Equal(ot.Id.ToString(), log.RecordKey);
        Assert.Equal(_user, log.Username);
        Assert.Null(log.Before);
        Assert.Contains("start_time", Keys(log.After));
        Assert.StartsWith("加班 小明 2030/01/07 18:00–20:00", log.Display);
        Assert.DoesNotContain("created_at", Keys(log.After));
    }

    [DbFact]
    public async Task 出勤新增有紀錄_主鍵是工號加日期()
    {
        await SeedAttendanceAsync();
        var attendance = Assert.Single(await LogsAsync("attendances"));
        Assert.Equal("C", attendance.Action);
        Assert.Matches(@"^T\w+\|2030-01-07$", attendance.RecordKey);
    }

    [DbFact]
    public async Task 改時間_一筆U_只含時間欄()
    {
        var empNo = await SeedAttendanceAsync();
        var ot = await AddOvertimeAsync(empNo);

        await using (var db = CreateContext())
        {
            var row = await db.Overtimes.SingleAsync(o => o.Id == ot.Id);
            row.StartTime = new TimeOnly(17, 0);
            row.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        var u = Assert.Single(await LogsAsync("overtimes"), l => l.Action == "U");
        Assert.Equal(["start_time"], Keys(u.Before));
        Assert.Equal(["start_time"], Keys(u.After));
        Assert.Contains("18:00", u.Before);
        Assert.Contains("17:00", u.After);
        Assert.Equal(ot.Id.ToString(), u.RecordKey);
    }

    [DbFact]
    public async Task 只有UpdatedAt變_不寫紀錄()
    {
        var empNo = await SeedAttendanceAsync();
        var ot = await AddOvertimeAsync(empNo);

        await using (var db = CreateContext())
        {
            var row = await db.Overtimes.SingleAsync(o => o.Id == ot.Id);
            row.UpdatedAt = DateTime.UtcNow.AddMinutes(5);
            await db.SaveChangesAsync();
        }

        Assert.DoesNotContain(await LogsAsync("overtimes"), l => l.Action == "U");
    }

    [DbFact]
    public async Task 刪請假_一筆D_含完整內容()
    {
        var empNo = await SeedAttendanceAsync();
        int id;
        await using (var db = CreateContext())
        {
            var leave = new Leave
            {
                EmpNo = empNo, WorkDate = Day, LeaveCode = "SICK",
                StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(12, 0), Note = "感冒"
            };
            db.Leaves.Add(leave);
            await db.SaveChangesAsync();
            id = leave.Id;
        }
        await using (var db = CreateContext())
        {
            db.Leaves.Remove(await db.Leaves.SingleAsync(l => l.Id == id));
            await db.SaveChangesAsync();
        }

        var d = Assert.Single(await LogsAsync("leaves"), l => l.Action == "D");
        Assert.Equal(id.ToString(), d.RecordKey);
        Assert.Null(d.After);
        Assert.Equal(["emp_no", "end_time", "id", "leave_code", "note", "start_time", "work_date"], Keys(d.Before));
        Assert.Contains("感冒", d.Before);
        Assert.Contains("請假 小明 2030/01/07 SICK 08:00–12:00", d.Display);
    }

    [DbFact]
    public async Task 沒有登入者_記system()
    {
        CurrentUser = null;
        await SeedAttendanceAsync();
        await using var db = CreateContext();
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.Username == "system" && a.TableName == "attendances"
            && a.Display.StartsWith("出勤") && a.RecordKey.EndsWith("|2030-01-07")));
    }

    [DbFact]
    public async Task 產生班表_只多一筆摘要_不逐筆記()
    {
        string empNo;
        await using (var db = CreateContext())
        {
            var emp = TestData.AddEmployee(db);
            var shift = TestData.AddShift(db);
            var crew = TestData.AddCrew(db);
            crew.RuleType = Codes.RuleType.Cycle;
            crew.AnchorDate = Day;
            crew.Segments.Add(new CrewSegment { Seq = 1, Kind = Codes.SegmentKind.Work, Days = 1 });
            db.EmployeeCrews.Add(new EmployeeCrew { EmpNo = emp.EmpNo, StartDate = new DateOnly(2029, 1, 1), CrewCode = crew.Code, ShiftCode = shift.Code });
            await db.SaveChangesAsync();
            empNo = emp.EmpNo;
        }
        var before = (await LogsAsync()).Count;

        await using (var db = CreateContext())
        {
            var summary = await new ScheduleGenerator(db, TimeProvider.System, _scope)
                .GenerateAsync(Day, Day.AddDays(6), empNo);
            Assert.Equal(7, summary.Inserted);
        }

        var logs = (await LogsAsync()).Skip(before).ToList();
        var one = Assert.Single(logs);
        Assert.Equal("attendances", one.TableName);
        Assert.Equal("C", one.Action);
        Assert.Equal("generate:2030-01-07~2030-01-13", one.RecordKey);
        Assert.Equal("產生班表 2030/01/07–2030/01/13", one.Display);

        await using var check = CreateContext();
        Assert.Equal(7, await check.Attendances.CountAsync(a => a.EmpNo == empNo));
    }

    [DbFact]
    public async Task SaveChanges失敗_audit也沒寫入()
    {
        // 沒有出勤就加班：違反外鍵，儲存失敗
        string empNo;
        await using (var db = CreateContext())
        {
            empNo = TestData.AddEmployee(db).EmpNo;
            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext())
        {
            db.Overtimes.Add(new Overtime { EmpNo = empNo, WorkDate = Day, StartTime = new TimeOnly(18, 0), EndTime = new TimeOnly(20, 0) });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        Assert.Empty(await LogsAsync("overtimes"));
    }
}
