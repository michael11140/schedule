using Schedule.Web.Data.Entities;
using Schedule.Web.Navigation;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>Service 的多語言：中文（PassThrough）維持原文、英文用 en.resx。</summary>
public class ServiceI18nTests
{
    static readonly PassThroughLocalizer Zh = new();
    static readonly EnglishLocalizer En = EnglishLocalizer.Instance;

    [Fact]
    public void 導覽列標題都有英文()
    {
        foreach (var s in NavMenu.Sections)
        {
            Assert.False(En[s.Title].ResourceNotFound, s.Title);
            foreach (var i in s.Items) Assert.False(En[i.Title].ResourceNotFound, i.Title);
        }
    }

    [Fact]
    public void 整個班_用旗標判斷_文字跟著語言()
    {
        Assert.True(TaskTimeline.IsWhole(null, null));
        Assert.True(TaskTimeline.IsWhole(new TimeOnly(8, 0), null));
        Assert.False(TaskTimeline.IsWhole(new TimeOnly(8, 0), new TimeOnly(9, 0)));
        Assert.Equal("整個班", TaskTimeline.TimeText(null, null, Zh));
        Assert.Equal("Whole shift", TaskTimeline.TimeText(null, null, En));
        Assert.Equal("08:00–09:30", TaskTimeline.TimeText(new TimeOnly(8, 0), new TimeOnly(9, 30), En));
    }

    [Fact]
    public void 出勤格子的短字()
    {
        static Attendance A(string code) => new() { AttendanceCode = code };
        var none = new Dictionary<string, ShiftType>();
        var types = new Dictionary<string, AttendanceType>();
        Assert.Equal("休", DayLook.Of(A(Codes.Attendance.Off), none, types, Zh).Short);
        Assert.Equal("國", DayLook.Of(A(Codes.Attendance.Holiday), none, types, Zh).Short);
        Assert.Equal("加", DayLook.Of(A(Codes.Attendance.Overtime), none, types, Zh).Short);
        Assert.Equal("假", DayLook.Of(A(Codes.Attendance.Leave), none, types, Zh).Short);
        Assert.Equal("Off", DayLook.Of(A(Codes.Attendance.Off), none, types, En).Short);
        Assert.Equal("PH", DayLook.Of(A(Codes.Attendance.Holiday), none, types, En).Short);
        Assert.Equal("OT", DayLook.Of(A(Codes.Attendance.Overtime), none, types, En).Short);
        Assert.Equal("Lv", DayLook.Of(A(Codes.Attendance.Leave), none, types, En).Short);
    }

    [Fact]
    public void 班組規則訊息_英文()
    {
        var zh = CrewRules.Validate(Zh, "x", [], null).Select(p => p.Message).ToList();
        Assert.Contains("請選規則", zh);
        var en = CrewRules.Validate(En, "x", [], null).Select(p => p.Message).ToList();
        Assert.Contains("Select a rule", en);
        Assert.Contains("At least one segment is required", en);
    }

    [Fact]
    public void 休息驗證訊息_英文()
    {
        var shift = new ShiftType { AttendStart = new TimeOnly(8, 0), AttendEnd = new TimeOnly(17, 0) };
        var window = new TimeSpanOnShift(0, 540);
        Assert.Equal("Break times are in 15-minute steps.",
            BreakPlan.Validate(En, shift, window, new TimeOnly(10, 5), new TimeOnly(10, 45)));
        Assert.Equal("休息時間以 15 分鐘為單位。",
            BreakPlan.Validate(Zh, shift, window, new TimeOnly(10, 5), new TimeOnly(10, 45)));
    }

    [Fact]
    public void 修改歷史的可讀文字_中文原樣_英文翻固定詞()
    {
        Assert.Equal("加班 小明 2026/12/07 18:00–20:00", AuditDiff.Localize("加班 小明 2026/12/07 18:00–20:00", Zh));
        Assert.Equal("Overtime 小明 2026/12/07 18:00–20:00", AuditDiff.Localize("加班 小明 2026/12/07 18:00–20:00", En));
        Assert.Equal("Leave 小明 2026/12/08 SICK 08:00–17:00", AuditDiff.Localize("請假 小明 2026/12/08 SICK 08:00–17:00", En));
        Assert.Equal("Task 2026/12/07 (whole shift) 清潔", AuditDiff.Localize("工作 2026/12/07 （整個班） 清潔", En));
        Assert.Equal("Task #12 employee 小明", AuditDiff.Localize("工作 #12 人員 小明", En));
        Assert.Equal("工作 #12 人員 小明", AuditDiff.Localize("工作 #12 人員 小明", Zh));
        Assert.Equal("Generate schedule 2026/12/01–2026/12/31", AuditDiff.Localize("產生班表 2026/12/01–2026/12/31", En));
        Assert.Equal("Daily notes 2026/12/08", AuditDiff.Localize("每日備註 2026/12/08", En));
        Assert.Equal("Attendance 小明 2026/12/08 OFF", AuditDiff.Localize("出勤 小明 2026/12/08 OFF", En));
        Assert.Equal("Break 小明 2026/12/08 12:00–12:30", AuditDiff.Localize("休息 小明 2026/12/08 12:00–12:30", En));
        Assert.Equal("employees", AuditDiff.Localize("employees", En));
    }

    [Fact]
    public void 欄名_英文()
    {
        Assert.Equal("Employee no.", AuditFields.Label("emp_no", En));
        Assert.Equal("工號", AuditFields.Label("emp_no", Zh));
    }

    [Fact]
    public void 帳號等級_英文()
    {
        Assert.Equal("超級管理者", Roles.Label(Roles.Super, Zh));
        Assert.False(En[Roles.Label(Roles.Super, Zh)].ResourceNotFound);
    }

    [Fact]
    public void 短日期_月日不補零()
    {
        Assert.Equal("12/8", DateText.ShortDate(new DateOnly(2026, 12, 8)));
        Assert.Equal("1/5 09:30", DateText.ShortDateTime(new DateTime(2026, 1, 5, 9, 30, 0)));
    }
}
