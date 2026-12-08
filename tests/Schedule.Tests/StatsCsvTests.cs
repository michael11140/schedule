using System.Globalization;
using Schedule.Web.Controllers;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>統計匯出的 CSV：虛構人員小明、小華。</summary>
public class StatsCsvTests
{
    static StatsRow[] Rows() =>
    [
        new StatsRow("A001", "小明", new MonthOvertime("A001", 20, 26.25m, 46, 9.5m)),
        new StatsRow("A002", "小華,\"阿華\"", new MonthOvertime("A002", 0, 0, 46)),
    ];

    [Fact]
    public void ToCsv_HeaderRowsTwoDecimalsAndOverFlag()
    {
        var csv = StatsController.ToCsv(Rows(), new PassThroughLocalizer());
        var lines = csv.Split("\r\n");
        Assert.Equal("工號,姓名,固定加班,登記加班,國定假日,合計,上限,超過上限", lines[0]);
        Assert.Equal("A001,小明,20,26.25,9.5,55.75,46,是", lines[1]);
        Assert.Equal("A002,\"小華,\"\"阿華\"\"\",0,0,0,0,46,", lines[2]);
        Assert.Equal("", lines[3]);
    }

    [Fact]
    public void ToCsv_英文介面欄名與是否超過用英文_人名不翻()
    {
        var old = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("en");
        try
        {
            var lines = StatsController.ToCsv(Rows(), EnglishLocalizer.Instance).Split("\r\n");
            Assert.Equal("Employee no.,Name,Fixed overtime,Registered overtime,Public holidays,Total,Limit,Over limit", lines[0]);
            Assert.Equal("A001,小明,20,26.25,9.5,55.75,46,Yes", lines[1]);
            Assert.Equal("A002,\"小華,\"\"阿華\"\"\",0,0,0,0,46,", lines[2]);
        }
        finally { CultureInfo.CurrentUICulture = old; }
    }
}
