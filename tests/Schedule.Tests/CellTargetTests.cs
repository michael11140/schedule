using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

public class CellTargetTests
{
    [Theory]
    // 上班：不論登入都去每日安排
    [InlineData(Codes.Attendance.Work, false, CellTargetKind.DayTasks)]
    [InlineData(Codes.Attendance.Work, true, CellTargetKind.DayTasks)]
    // 休假（沒有班）：沒登入去每日安排，登入去新增加班
    [InlineData(Codes.Attendance.Off, false, CellTargetKind.DayTasks)]
    [InlineData(Codes.Attendance.Off, true, CellTargetKind.NewOvertime)]
    [InlineData(Codes.Attendance.Holiday, false, CellTargetKind.DayTasks)]
    [InlineData(Codes.Attendance.Holiday, true, CellTargetKind.NewOvertime)]
    // 已是休息日加班：每日安排
    [InlineData(Codes.Attendance.Overtime, false, CellTargetKind.DayTasks)]
    [InlineData(Codes.Attendance.Overtime, true, CellTargetKind.DayTasks)]
    // 請整天假：每日安排
    [InlineData(Codes.Attendance.Leave, false, CellTargetKind.DayTasks)]
    [InlineData(Codes.Attendance.Leave, true, CellTargetKind.DayTasks)]
    public void For_全部組合(string code, bool loggedIn, CellTargetKind expected) =>
        Assert.Equal(expected, CellTarget.For(code, loggedIn));
}
