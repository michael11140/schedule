using Schedule.Web.Data;
using Schedule.Web.Data.Entities;

namespace Schedule.Tests.Db;

/// <summary>假資料 helper：只 Add 不 Save，由測試決定何時儲存。代碼一律以 T 開頭＋亂數，避免互撞。</summary>
public static class TestData
{
    public static string NewSuffix() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    public static Employee AddEmployee(AppDbContext db, string? empNo = null, string name = "小明")
    {
        var e = new Employee { EmpNo = empNo ?? "T" + NewSuffix(), Name = name, EmpType = Codes.EmpType.DL };
        db.Employees.Add(e);
        return e;
    }

    public static ShiftType AddShift(AppDbContext db, string? code = null)
    {
        var s = new ShiftType
        {
            Code = code ?? "T" + NewSuffix(),
            Name = "測試班別",
            ShortName = "測",
            AttendStart = new TimeOnly(8, 0),
            AttendEnd = new TimeOnly(17, 0),
            RegularStart = new TimeOnly(8, 0),
            RegularEnd = new TimeOnly(17, 0),
        };
        db.ShiftTypes.Add(s);
        return s;
    }

    /// <summary>假班組：每週型，不需要起算日與分段。</summary>
    public static Crew AddCrew(AppDbContext db, string? code = null)
    {
        var c = new Crew { Code = code ?? "T" + NewSuffix(), Name = "測試班組", RuleType = Codes.RuleType.Weekly };
        db.Crews.Add(c);
        return c;
    }

    /// <summary>假出勤。出勤代碼用內建的 WORK（種子資料）。</summary>
    public static Attendance AddAttendance(AppDbContext db, Employee emp, Crew crew, ShiftType? shift, DateOnly date)
    {
        var a = new Attendance
        {
            EmpNo = emp.EmpNo,
            WorkDate = date,
            CrewCode = crew.Code,
            ShiftCode = shift?.Code,
            AttendanceCode = Codes.Attendance.Work,
        };
        db.Attendances.Add(a);
        return a;
    }
}
