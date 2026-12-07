using Microsoft.EntityFrameworkCore;

namespace Schedule.Tests.Db;

public class DbTransactionTests : DbTest
{
    [DbFact]
    public async Task 新增假員工查得到_撤銷後查不到()
    {
        var empNo = "T" + Rnd;
        await using (var db = CreateContext())
        {
            TestData.AddEmployee(db, empNo);
            await db.SaveChangesAsync();
        }

        // 另一個 context 共用同一個交易，看得到
        await using (var db2 = CreateContext())
            Assert.True(await db2.Employees.AnyAsync(e => e.EmpNo == empNo));

        // 交易外（新連線）看不到：證明沒有被提交
        await using var outside = new Npgsql.NpgsqlConnection(DbFixture.ConnectionString);
        await outside.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand("select count(*) from employees where emp_no = @p", outside);
        cmd.Parameters.AddWithValue("p", empNo);
        Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    [DbFact]
    public async Task 假班別班組出勤可一起寫入()
    {
        await using var db = CreateContext();
        var emp = TestData.AddEmployee(db);
        var shift = TestData.AddShift(db);
        var crew = TestData.AddCrew(db);
        TestData.AddAttendance(db, emp, crew, shift, new DateOnly(2026, 1, 5));
        await db.SaveChangesAsync();

        Assert.Equal(1, await db.Attendances.CountAsync(a => a.EmpNo == emp.EmpNo));
    }
}
