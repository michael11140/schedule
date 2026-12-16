using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>時間都是同一條時間軸上的分鐘：08:00 = 480、12:00 = 720。</summary>
public class BreakRuleTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);
    private static TimeSpanOnShift S(int a, int b) => new(a, b);

    [Fact]
    public void LongStretch_IsWholeStretch_WithWorkHours()
        // 17:30–22:00 沒休息：整段一筆、4.5 小時（Check 只記到 4 小時那點）
        => Assert.Equal([(S(1050, 1320), 270)], BreakRule.LongStretches([S(1050, 1320)], []));

    [Fact]
    public void LongStretch_ShortBreakInside_NotCountedAsWork()
        // 08:00–13:00 中間休 15 分鐘（不夠 30）：一整段，工作 285 分鐘
        => Assert.Equal([(S(480, 780), 285)], BreakRule.LongStretches([S(480, 780)], [S(600, 615)]));

    [Fact]
    public void LongStretch_ExactlyFourHours_None()
        => Assert.Empty(BreakRule.LongStretches([S(480, 720)], []));

    [Fact]
    public void LongStretch_RestResets_OnlyLaterStretch()
        // 07:30–11:30 工作 4 小時、休 11:30–12:45、12:45–17:30 工作 4.75 小時 → 只有後面那段
        => Assert.Equal([(S(765, 1050), 285)], BreakRule.LongStretches([S(450, 1050)], [S(690, 765)]));

    [Fact]
    public void ExactlyFourHours_IsNotAViolation()
        => Assert.Empty(BreakRule.Check([S(480, 720)], []));

    [Fact]
    public void FourHoursFifteen_WithoutBreak_IsAViolation()
        => Assert.Equal([S(480, 720)], BreakRule.Check([S(480, 735)], []));

    [Fact]
    public void TwoFifteenMinuteBreaks_AddUpToThirty_CountAsRest()
    {
        // 08:00–14:00，休息 11:00–11:15、12:00–12:15：第二段休完累計 30 分鐘，前面工作 3h＋45m 沒超過 4 小時
        Assert.Empty(BreakRule.Check([S(480, 840)], [S(660, 675), S(720, 735)]));
    }

    [Fact]
    public void OneFifteenMinuteBreak_IsNotEnough()
        => Assert.Equal([S(480, 735)], BreakRule.Check([S(480, 840)], [S(660, 675)]));

    [Fact]
    public void ThirtyMinuteBreak_ResetsTheCount()
    {
        // 08:00–16:30，12:00–12:30 休息：前 4 小時、後 4 小時，都剛好不超過
        Assert.Empty(BreakRule.Check([S(480, 990)], [S(720, 750)]));
        // 後面多 15 分鐘就超過
        Assert.Equal([S(750, 990)], BreakRule.Check([S(480, 1005)], [S(720, 750)]));
    }

    [Fact]
    public void BreakOverlappingWork_CountsAsRest_NotAsWork()
    {
        // 工作 08:00–12:30，其中 12:00–12:30 是休息：實際工作 4 小時，不算違反
        Assert.Empty(BreakRule.Check([S(480, 750)], [S(720, 750)]));
    }

    [Fact]
    public void Leave_CutsTheWorkWindows_AndDoesNotCountAsWork()
    {
        // 08:00–10:00＋11:00–13:00（10:00–11:00 請假）共 4 小時 → 不違反
        Assert.Empty(BreakRule.Check([S(480, 600), S(660, 780)], []));
        // 08:00–11:00＋12:00–15:00（11:00–12:00 請假）：請假的 1 小時算休息、歸零，兩段各 3 小時 → 不違反
        Assert.Empty(BreakRule.Check([S(480, 660), S(720, 900)], []));
        // 請假只有 15 分鐘（不夠 30）：08:00–11:00＋11:15–14:15 連續工作 6 小時 → 違反
        Assert.Equal([S(480, 735)], BreakRule.Check([S(480, 660), S(675, 855)], []));
    }

    [Fact]
    public void GapBetweenWorkWindows_CountsAsRest()
    {
        // 夜間加班到 03:30（-30..210）、班 07:30–11:30（450..690）：中間空檔算休息，不會連成 8 小時
        Assert.Empty(BreakRule.Check([S(-30, 210), S(450, 690)], []));
        Assert.Empty(BreakRule.LongStretches([S(-30, 210), S(450, 690)], []));
        // 空檔只有 15 分鐘（不夠 30）：08:00–10:00＋10:15–13:00 工作照樣累計
        Assert.Equal([S(480, 735)], BreakRule.Check([S(480, 600), S(615, 780)], []));
        Assert.Equal([(S(480, 780), 285)], BreakRule.LongStretches([S(480, 600), S(615, 780)], []));
        // 空檔剛好 30 分鐘就歸零
        Assert.Empty(BreakRule.Check([S(480, 600), S(630, 870)], []));
    }

    [Fact]
    public void WorkAfterViolation_StartsANewRound()
        => Assert.Equal([S(480, 720), S(720, 960)], BreakRule.Check([S(480, 1005)], []));

    [Fact]
    public void NightShiftAcrossMidnight_UsesTheShiftAxis()
    {
        // 夜班 20:00–08:00（1200–1920），01:00–01:30 休息（1500–1530）
        var night = new ShiftType { Code = "N", AttendStart = T(20), AttendEnd = T(8) };
        var work = BreakRule.WorkWindows(night, [], []);
        var rest = TaskTimeline.Span(night, T(1), T(1, 30));
        Assert.Equal(S(1500, 1530), rest);
        Assert.Equal([S(1200, 1440), S(1530, 1770)], BreakRule.Check(work, [rest]));
    }

    [Fact]
    public void NoWorkWindows_NoViolations()
        => Assert.Empty(BreakRule.Check([], [S(480, 510)]));

    [Fact]
    public void WorkWindows_ShiftPlusOvertimeMinusLeave()
    {
        var day = new ShiftType { Code = "D", AttendStart = T(8), AttendEnd = T(17) };
        var ot = TestOvertime.Make("E1", new DateOnly(2026, 1, 5), T(17), T(19));
        var leave = new Leave { StartTime = T(10), EndTime = T(11) };
        Assert.Equal([S(480, 600), S(660, 1140)], BreakRule.WorkWindows(day, [ot], [leave]));
    }

    [Fact]
    public void WorkWindows_WholeDayLeave_LeavesNothing()
    {
        var day = new ShiftType { Code = "D", AttendStart = T(8), AttendEnd = T(17) };
        Assert.Empty(BreakRule.WorkWindows(day, [], [new Leave { StartTime = T(8), EndTime = T(17) }]));
    }
}
