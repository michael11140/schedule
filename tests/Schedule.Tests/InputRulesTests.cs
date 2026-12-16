using System.ComponentModel.DataAnnotations;
using Schedule.Web.Areas.Admin.Controllers;
using Schedule.Web.Controllers;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>
/// T5：網頁上拿掉的規則提示，每一條有伺服器端驗證的規則都在這裡有測試。
/// 欄位驗證屬性用 Validator.TryValidateObject；其餘是 Services 的純函式。
/// </summary>
public class InputRulesTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);

    private static List<ValidationResult> Validate(object o)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(o, new ValidationContext(o), results, validateAllProperties: true);
        return results;
    }

    private static bool Fails(object o, string member) => Validate(o).Any(r => r.MemberNames.Contains(member));

    // ---- 密碼至少 8 個字 ----

    [Fact]
    public void 密碼至少8個字_改密碼_第一組管理員_新增帳號()
    {
        Assert.True(Fails(new ChangePasswordInput { CurrentPassword = "x", NewPassword = "1234567", ConfirmPassword = "1234567" }, "NewPassword"));
        Assert.False(Fails(new ChangePasswordInput { CurrentPassword = "x", NewPassword = "12345678", ConfirmPassword = "12345678" }, "NewPassword"));
        Assert.True(Fails(new SetupInput { Username = "a", DisplayName = "小明", Password = "1234567", ConfirmPassword = "1234567" }, "Password"));
        Assert.False(Fails(new SetupInput { Username = "a", DisplayName = "小明", Password = "12345678", ConfirmPassword = "12345678" }, "Password"));
        Assert.True(Fails(new NewUserInput { Username = "a", DisplayName = "小明", Password = "1234567", ConfirmPassword = "1234567" }, "Password"));
        Assert.False(Fails(new NewUserInput { Username = "a", DisplayName = "小明", Password = "12345678", ConfirmPassword = "12345678" }, "Password"));
    }

    [Fact]
    public void 兩次密碼要一致()
    {
        Assert.True(Fails(new ChangePasswordInput { CurrentPassword = "x", NewPassword = "12345678", ConfirmPassword = "12345679" }, "ConfirmPassword"));
        Assert.True(Fails(new NewUserInput { Username = "a", DisplayName = "小明", Password = "12345678", ConfirmPassword = "x" }, "ConfirmPassword"));
    }

    // ---- 格子顯示字最多 2 個字 ----

    [Fact]
    public void 格子顯示字最多2個字_班別與假別()
    {
        ShiftInput Shift(string? s) => new()
        {
            Code = "A", Name = "A 班", ShortName = s, AttendStart = T(8), AttendEnd = T(17), RegularStart = T(8), RegularEnd = T(17)
        };
        Assert.True(Fails(Shift("日班班"), "ShortName"));
        Assert.False(Fails(Shift("日班"), "ShortName"));
        Assert.False(Fails(Shift(null), "ShortName"));
        Assert.True(Fails(new LeaveTypeInput { Code = "L1", Name = "事假", ShortName = "事假假" }, "ShortName"));
        Assert.False(Fails(new LeaveTypeInput { Code = "L1", Name = "事假", ShortName = "事" }, "ShortName"));
    }

    // ---- 班別：工時上限範圍、顏色、必填時間 ----

    [Fact]
    public void 班別_月加班上限0到999_每日工時上限1到24()
    {
        ShiftInput Shift(decimal monthly, decimal daily) => new()
        {
            Code = "A", Name = "A 班", AttendStart = T(8), AttendEnd = T(17), RegularStart = T(8), RegularEnd = T(17),
            MonthlyOtCap = monthly, DailyHourCap = daily
        };
        Assert.True(Fails(Shift(-1, 12), "MonthlyOtCap"));
        Assert.True(Fails(Shift(1000, 12), "MonthlyOtCap"));
        Assert.False(Fails(Shift(0, 12), "MonthlyOtCap"));
        Assert.True(Fails(Shift(46, 0.5m), "DailyHourCap"));
        Assert.True(Fails(Shift(46, 25), "DailyHourCap"));
        Assert.False(Fails(Shift(46, 24), "DailyHourCap"));
    }

    [Fact]
    public void 顏色要是_井字加6碼十六進位()
    {
        Assert.True(Fails(new LeaveTypeInput { Code = "L1", Name = "事假", Color = "red" }, "Color"));
        Assert.True(Fails(new LeaveTypeInput { Code = "L1", Name = "事假", Color = "#12345" }, "Color"));
        Assert.False(Fails(new LeaveTypeInput { Code = "L1", Name = "事假", Color = "#A1b2C3" }, "Color"));
        Assert.True(Fails(new TaskCategoryInput { Code = "C1", Name = "保養", Color = "#GGGGGG" }, "Color"));
    }

    [Fact]
    public void 班別_到班離班與正常工時必填()
    {
        var shift = new ShiftInput { Code = "A", Name = "A 班" };
        foreach (var m in new[] { "AttendStart", "AttendEnd", "RegularStart", "RegularEnd" })
            Assert.True(Fails(shift, m), m);
    }

    // ---- 代碼：必填、只能英數 - _ ----

    [Theory]
    [InlineData("")]
    [InlineData("A 班")]
    [InlineData("甲")]
    public void 代碼必填且只能用英文數字減號底線(string code)
    {
        Assert.True(Fails(new LeaveTypeInput { Code = code, Name = "事假" }, "Code"));
        Assert.True(Fails(new LineInput { Code = code, Name = "L1" }, "Code"));
        Assert.True(Fails(new TaskItemInput { Code = code, CategoryCode = "C", Name = "x" }, "Code"));
    }

    [Fact]
    public void 代碼_合法的不報錯()
    {
        Assert.False(Fails(new LeaveTypeInput { Code = "A-1_b", Name = "事假" }, "Code"));
    }

    [Fact]
    public void 名稱與類別必填()
    {
        Assert.True(Fails(new LineInput { Code = "L1", Name = "" }, "Name"));
        Assert.True(Fails(new TaskItemInput { Code = "T1", CategoryCode = "", Name = "x" }, "CategoryCode"));
        Assert.True(Fails(new HolidayInput { Name = "" }, "Name"));
        Assert.True(Fails(new HolidayInput { Name = "元旦" }, "Date"));
    }

    // ---- 工作項目：適用機台類型 ----

    [Fact]
    public void 適用機台類型_長度上限300()
    {
        Assert.True(Fails(new TaskItemInput { Code = "T1", CategoryCode = "C", Name = "x", NewEquipTypes = new string('a', 301) }, "NewEquipTypes"));
        Assert.False(Fails(new TaskItemInput { Code = "T1", CategoryCode = "C", Name = "x", NewEquipTypes = "A, B" }, "NewEquipTypes"));
    }

    [Fact]
    public void 適用機台類型_勾選加新增_不分大小寫去重複_都沒有表示不限()
    {
        Assert.Equal(["Press", "Mold", "Cut"], TaskItemsController.CombineEquipTypes(["Press", "Mold"], " press，Cut, mold"));
        Assert.Equal(["A"], TaskItemsController.CombineEquipTypes(null, "A"));
        Assert.Empty(TaskItemsController.CombineEquipTypes([], " "));
        Assert.Empty(TaskItemsController.CombineEquipTypes(null, null));
    }

    [Fact]
    public void 適用機台類型_逗號分開_去空白_不分大小寫去重複_留空表示不限()
    {
        Assert.Equal(["A", "b"], TaskItemsController.ParseEquipTypes(" A ，b、a, B"));
        Assert.Empty(TaskItemsController.ParseEquipTypes("  "));
        Assert.Empty(TaskItemsController.ParseEquipTypes(null));
        // 機台類型寫法不分大小寫、前後空白，仍然對得上
        Assert.True(TaskTimeline.Fits(["Press"], " press "));
        Assert.False(TaskTimeline.Fits(["Press"], "Mold"));
        Assert.True(TaskTimeline.Fits([], "Mold"));
    }

    // ---- 備註、說明長度 ----

    [Fact]
    public void 備註最多200字()
    {
        var long201 = new string('x', 201);
        Assert.True(Fails(new OvertimeInput { Note = long201 }, "Note"));
        Assert.True(Fails(new LeaveInput { Note = long201 }, "Note"));
        Assert.True(Fails(new EmployeeInput { EmpNo = "T1", Name = "小明", Note = long201 }, "Note"));
        Assert.False(Fails(new OvertimeInput { Note = new string('x', 200) }, "Note"));
    }

    [Fact]
    public void 加班與請假_日期與時間必填()
    {
        Assert.True(Fails(new OvertimeInput(), "Date"));
        Assert.True(Fails(new OvertimeInput(), "StartDate"));
        Assert.True(Fails(new OvertimeInput(), "Start"));
        Assert.True(Fails(new OvertimeInput(), "EndDate"));
        Assert.True(Fails(new OvertimeInput(), "End"));
        Assert.True(Fails(new LeaveInput(), "From"));
    }

    // ---- 時間：15（工作 5）分鐘為單位、開始不等於結束 ----

    [Fact]
    public void 時間以15分鐘為單位()
    {
        Assert.Empty(TimeInputRules.Check(T(8, 15), T(9, 45), 15));
        Assert.Equal([TimeInputRules.Problem.StartNotOnStep], TimeInputRules.Check(T(8, 10), T(9), 15));
        Assert.Equal([TimeInputRules.Problem.EndNotOnStep], TimeInputRules.Check(T(8), T(9, 5), 15));
        Assert.Equal([TimeInputRules.Problem.StartNotOnStep, TimeInputRules.Problem.EndNotOnStep], TimeInputRules.Check(T(8, 1), T(9, 1), 15));
    }

    [Fact]
    public void 工作時間以5分鐘為單位()
    {
        Assert.Empty(TimeInputRules.Check(T(17, 35), T(21, 55), 5));
        Assert.Equal([TimeInputRules.Problem.StartNotOnStep], TimeInputRules.Check(T(17, 32), T(21, 55), 5));
    }

    [Fact]
    public void 開始不能等於結束_但結束早於開始是跨夜_不算錯()
    {
        Assert.Equal([TimeInputRules.Problem.StartEqualsEnd], TimeInputRules.Check(T(8), T(8), 15));
        Assert.Empty(TimeInputRules.Check(T(8), T(8), 15, allowSame: true));
        Assert.Empty(TimeInputRules.Check(T(22), T(2), 15));
    }

    [Fact]
    public void 沒填的時間不在這裡檢查_必填另外驗()
    {
        Assert.Empty(TimeInputRules.Check(null, null, 15));
        Assert.Empty(TimeInputRules.Check(T(8), null, 15));
    }

    // ---- 同一人時段重疊 ----

    [Fact]
    public void 請假時段重疊_判斷()
    {
        var day = new ShiftType { Code = "DAY", AttendStart = T(8), AttendEnd = T(17) };
        Assert.True(LeaveController.Overlaps(day, T(9), T(11), T(10), T(12)));
        Assert.False(LeaveController.Overlaps(day, T(9), T(10), T(10), T(12)));   // 接在一起不算重疊
    }

    // ---- 班別時間欄位：成對、不同、休息 2 要先有休息 1 ----

    [Fact]
    public void 班別時間_開始結束要一起填_或兩個都空()
    {
        Assert.Equal(ShiftRules.PairCheck.Ok, ShiftRules.CheckPair(null, null));
        Assert.Equal(ShiftRules.PairCheck.Incomplete, ShiftRules.CheckPair(T(8), null));
        Assert.Equal(ShiftRules.PairCheck.Incomplete, ShiftRules.CheckPair(null, T(8)));
        Assert.Equal(ShiftRules.PairCheck.Same, ShiftRules.CheckPair(T(8), T(8)));
        Assert.Equal(ShiftRules.PairCheck.Ok, ShiftRules.CheckPair(T(20), T(8)));   // 跨午夜
    }

    [Fact]
    public void 休息2要先有休息1()
    {
        Assert.True(ShiftRules.Break2NeedsBreak1(null, T(15)));
        Assert.False(ShiftRules.Break2NeedsBreak1(T(12), T(15)));
        Assert.False(ShiftRules.Break2NeedsBreak1(null, null));
    }

    // ---- 班組輪班規則 ----

    private static (string, int) Work(int d) => (Codes.SegmentKind.Work, d);
    private static (string, int) Off(int d) => (Codes.SegmentKind.Off, d);
    private static readonly DateOnly Anchor = new(2026, 12, 7);

    private static List<string> Fields(string rule, (string, int)[] segs, DateOnly? anchor) =>
        CrewRules.Validate(new PassThroughLocalizer(), rule, segs, anchor).Select(p => p.Field + ":" + p.Message).ToList();

    [Fact]
    public void 班組_合法的週期與星期規則不報錯()
    {
        Assert.Empty(CrewRules.Validate(new PassThroughLocalizer(), Codes.RuleType.Cycle, [Work(4), Off(2)], Anchor));
        Assert.Empty(CrewRules.Validate(new PassThroughLocalizer(), Codes.RuleType.Weekly, [Work(5), Off(2)], null));
    }

    [Fact]
    public void 班組_規則要選()
        => Assert.Contains("RuleType:請選規則", Fields("x", [Work(1)], Anchor));

    [Fact]
    public void 班組_至少一段()
        => Assert.Contains("Segments:至少要有一段", Fields(Codes.RuleType.Cycle, [], Anchor));

    [Fact]
    public void 班組_每段1到60天()
    {
        Assert.Contains("Segments:每段天數要在 1～60 天", Fields(Codes.RuleType.Cycle, [Work(0)], Anchor));
        Assert.Contains("Segments:每段天數要在 1～60 天", Fields(Codes.RuleType.Cycle, [Work(61)], Anchor));
        Assert.DoesNotContain("Segments:每段天數要在 1～60 天", Fields(Codes.RuleType.Cycle, [Work(60)], Anchor));
    }

    [Fact]
    public void 班組_每段要選上班或休假()
        => Assert.Contains("Segments:每段要選上班或休假", Fields(Codes.RuleType.Cycle, [("X", 1), Work(1)], Anchor));

    [Fact]
    public void 班組_至少一段上班()
        => Assert.Contains("Segments:至少要有一段上班", Fields(Codes.RuleType.Cycle, [Off(2)], Anchor));

    [Fact]
    public void 班組_照星期排天數要剛好7天()
    {
        Assert.Contains("Segments:照星期排：從星期一算起，各段天數加起來要剛好 7 天", Fields(Codes.RuleType.Weekly, [Work(5), Off(1)], null));
        Assert.DoesNotContain("Segments:照星期排：從星期一算起，各段天數加起來要剛好 7 天", Fields(Codes.RuleType.Weekly, [Work(5), Off(2)], null));
        // 週期輪班不受 7 天限制
        Assert.Empty(CrewRules.Validate(new PassThroughLocalizer(), Codes.RuleType.Cycle, [Work(4), Off(2)], Anchor));
    }

    [Fact]
    public void 班組_週期輪班要有起算日_照星期排不用()
    {
        Assert.Contains("AnchorDate:週期輪班要有起算日", Fields(Codes.RuleType.Cycle, [Work(4), Off(2)], null));
        Assert.DoesNotContain("AnchorDate:週期輪班要有起算日", Fields(Codes.RuleType.Weekly, [Work(5), Off(2)], null));
    }

    // ---- 還沒設定完時，首頁要帶去哪裡設定 ----

    [Fact]
    public void 設定進度_下一步要去的畫面()
    {
        Assert.Equal(("", "Account", "Setup"), new SetupStatus(false, false, false, 0, false).NextTarget);
        Assert.Equal(("Admin", "Shifts", "Index"), new SetupStatus(true, false, false, 0, false).NextTarget);
        Assert.Equal(("Admin", "Crews", "Index"), new SetupStatus(true, true, false, 0, false).NextTarget);
        Assert.Equal(("Admin", "Employees", "Index"), new SetupStatus(true, true, true, 0, false).NextTarget);
        Assert.Equal(("Admin", "Generate", "Index"), new SetupStatus(true, true, true, 3, false).NextTarget);
    }

    // ---- 班別三個每月加班上限的順序 ----

    [Theory]
    [InlineData(46, 60, 80, ShiftRules.CapCheck.Ok)]
    [InlineData(46, 46, 46, ShiftRules.CapCheck.Ok)]      // 可以相等
    [InlineData(46, 45.5, 80, ShiftRules.CapCheck.AbnormalBelowCap)]
    [InlineData(46, 60, 59.5, ShiftRules.CapCheck.FinalBelowAbnormal)]
    [InlineData(46, 40, 30, ShiftRules.CapCheck.AbnormalBelowCap)] // 兩個都錯：先報異常
    public void 班別加班上限_順序(double cap, double abnormal, double final, ShiftRules.CapCheck expected)
    {
        Assert.Equal(expected, ShiftRules.CheckCaps((decimal)cap, (decimal)abnormal, (decimal)final));
    }
}
