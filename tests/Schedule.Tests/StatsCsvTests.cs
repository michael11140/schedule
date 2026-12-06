using Schedule.Web.Controllers;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>統計匯出的 CSV：虛構人員小明、小華。</summary>
public class StatsCsvTests
{
    [Fact]
    public void ToCsv_HeaderRowsTwoDecimalsAndOverFlag()
    {
        var csv = StatsController.ToCsv(
        [
            new StatsRow("A001", "小明", new MonthOvertime("A001", 20, 26.25m, 46, 9.5m)),
            new StatsRow("A002", "小華,\"阿華\"", new MonthOvertime("A002", 0, 0, 46)),
        ]);
        var lines = csv.Split("\r\n");
        Assert.Equal("工號,姓名,固定加班,登記加班,國定假日,合計,上限,超過上限", lines[0]);
        Assert.Equal("A001,小明,20,26.25,9.5,55.75,46,是", lines[1]);
        Assert.Equal("A002,\"小華,\"\"阿華\"\"\",0,0,0,0,46,", lines[2]);
        Assert.Equal("", lines[3]);
    }
}
