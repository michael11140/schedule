using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>班組期間歷史的修改、刪除規則。虛構班組 A、B、C。</summary>
public class CrewPeriodChainTests
{
    private static DateOnly D(int m, int d) => new(2026, m, d);

    // A：1/1–3/31、B：4/1–5/31、C：6/1–至今
    private static List<EmployeeCrew> Chain() =>
    [
        new() { EmpNo = "X", StartDate = D(1, 1), EndDate = D(3, 31), CrewCode = "A" },
        new() { EmpNo = "X", StartDate = D(4, 1), EndDate = D(5, 31), CrewCode = "B" },
        new() { EmpNo = "X", StartDate = D(6, 1), EndDate = null, CrewCode = "C" },
    ];

    [Fact]
    public void CheckNewStart_MustStayBetweenNeighbours()
    {
        var p = Chain();
        Assert.Null(CrewPeriodChain.CheckNewStart(new PassThroughLocalizer(), p, p[1], D(4, 15)));
        Assert.Null(CrewPeriodChain.CheckNewStart(new PassThroughLocalizer(), p, p[1], D(1, 2)));
        Assert.NotNull(CrewPeriodChain.CheckNewStart(new PassThroughLocalizer(), p, p[1], D(1, 1)));   // 撞到上一段的開始日
        Assert.NotNull(CrewPeriodChain.CheckNewStart(new PassThroughLocalizer(), p, p[1], D(6, 1)));   // 撞到下一段的開始日
        Assert.Null(CrewPeriodChain.CheckNewStart(new PassThroughLocalizer(), p, p[0], D(2, 1)));      // 第一段往後挪可以
        Assert.Null(CrewPeriodChain.CheckNewStart(new PassThroughLocalizer(), p, p[2], D(12, 1)));     // 最後一段往後挪可以
    }

    [Fact]
    public void MoveStart_PreviousEndFollows()
    {
        var p = Chain();
        var prev = CrewPeriodChain.MoveStart(p, p[1], D(4, 15));
        Assert.Same(p[0], prev);
        Assert.Equal(D(4, 14), p[0].EndDate);
        Assert.Null(CrewPeriodChain.MoveStart(p, p[0], D(1, 5)));          // 第一段沒有上一段
    }

    [Fact]
    public void ExtendPreviousOver_UndoesCrewChange()
    {
        var p = Chain();
        Assert.Same(p[1], CrewPeriodChain.ExtendPreviousOver(p, p[2]));    // 刪最後一段：上一段變成至今
        Assert.Null(p[1].EndDate);

        p = Chain();
        CrewPeriodChain.ExtendPreviousOver(p, p[1]);                        // 刪中間一段：上一段接到它的結束日
        Assert.Equal(D(5, 31), p[0].EndDate);

        p = Chain();
        Assert.Null(CrewPeriodChain.ExtendPreviousOver(p, p[0]));          // 刪第一段：沒有上一段可延長
    }
}
