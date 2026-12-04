using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>
/// 測試用的虛構班組：A/B/C 三組做四休二，起算日各差兩天，所以每天剛好一組輪休。
/// 日期用 D(1) 表示測試期間的第 1 天（任意選的日子，跟實際排班無關）。
/// </summary>
public class RotationCalculatorTests
{
    internal static readonly DateOnly Day1 = new(2030, 3, 3);
    internal static DateOnly D(int day) => Day1.AddDays(day - 1);

    internal static Crew FourTwo(string code, DateOnly anchor) => new()
    {
        Code = code, RuleType = Codes.RuleType.Cycle, AnchorDate = anchor,
        Segments =
        [
            new CrewSegment { Seq = 1, Kind = Codes.SegmentKind.Work, Days = 4 },
            new CrewSegment { Seq = 2, Kind = Codes.SegmentKind.Off, Days = 2 }
        ]
    };

    internal static readonly Crew A = FourTwo("A", D(2));
    internal static readonly Crew B = FourTwo("B", D(4));
    internal static readonly Crew C = FourTwo("C", D(6));

    /// <summary>三組錯開兩天的做四休二：每天輪休的班組（第 1 天起）。</summary>
    private const string ExpectedRestRow = "ABBCCAABBCCAABBCCAABBCCAABBCCA";

    [Fact]
    public void ThreeCrewsFourTwo_ExactlyOneCrewRestsEachDay()
    {
        for (var day = 1; day <= 30; day++)
        {
            var resting = new[] { A, B, C }
                .Where(c => RotationCalculator.Resolve(c, D(day)) == DayKind.Off)
                .Select(c => c.Code).ToList();

            Assert.Equal([ExpectedRestRow[day - 1].ToString()], resting);
        }
    }

    [Fact]
    public void Cycle_WorksBeforeAnchorDate()
    {
        // 起算日前兩天是上一輪的第 5、6 天（休），前三天是第 4 天（上）
        Assert.Equal(DayKind.Off, RotationCalculator.Resolve(A, D(0)));
        Assert.Equal(DayKind.Off, RotationCalculator.Resolve(A, D(1)));
        Assert.Equal(DayKind.Work, RotationCalculator.Resolve(A, D(-1)));
    }

    [Fact]
    public void Cycle_MultipleSegments()
    {
        // 做二休三做二休二，一輪 9 天
        var crew = new Crew
        {
            Code = "T", RuleType = Codes.RuleType.Cycle, AnchorDate = D(1),
            Segments =
            [
                new CrewSegment { Seq = 1, Kind = "WORK", Days = 2 },
                new CrewSegment { Seq = 2, Kind = "OFF", Days = 3 },
                new CrewSegment { Seq = 3, Kind = "WORK", Days = 2 },
                new CrewSegment { Seq = 4, Kind = "OFF", Days = 2 }
            ]
        };
        var pattern = string.Concat(Enumerable.Range(1, 18).Select(i =>
            RotationCalculator.Resolve(crew, D(i)) == DayKind.Work ? "上" : "休"));
        Assert.Equal("上上休休休上上休休上上休休休上上休休", pattern);
    }

    [Fact]
    public void Weekly_FollowsHolidaysAndMakeupDays()
    {
        var crew = new Crew
        {
            Code = "DAY", RuleType = Codes.RuleType.Weekly, FollowsHolidays = true,
            Segments =
            [
                new CrewSegment { Seq = 1, Kind = "WORK", Days = 5 },
                new CrewSegment { Seq = 2, Kind = "OFF", Days = 2 }
            ]
        };
        var holidays = new Dictionary<DateOnly, string>
        {
            [new(2027, 1, 1)] = Codes.HolidayKind.Holiday, // 星期五
            [new(2027, 1, 9)] = Codes.HolidayKind.Makeup   // 星期六
        };

        Assert.Equal(DayKind.Work, RotationCalculator.Resolve(crew, new(2026, 12, 28), holidays)); // 一
        Assert.Equal(DayKind.Holiday, RotationCalculator.Resolve(crew, new(2027, 1, 1), holidays));
        Assert.Equal(DayKind.Off, RotationCalculator.Resolve(crew, new(2027, 1, 2), holidays));     // 六
        Assert.Equal(DayKind.Work, RotationCalculator.Resolve(crew, new(2027, 1, 9), holidays));    // 補班
    }

    [Fact]
    public void Cycle_IgnoresHolidays()
    {
        var holidays = new Dictionary<DateOnly, string> { [D(2)] = Codes.HolidayKind.Holiday };
        Assert.Equal(DayKind.Work, RotationCalculator.Resolve(A, D(2), holidays));
    }
}
