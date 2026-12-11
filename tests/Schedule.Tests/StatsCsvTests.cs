using System.Globalization;
using Schedule.Web.Controllers;
using Schedule.Web.Services;

namespace Schedule.Tests;

/// <summary>統計匯出的 CSV：虛構人員小明、小華。</summary>
public class StatsCsvTests
{
    static StatsRow[] Rows() =>
    [
        new StatsRow("A001", "小明", new MonthOvertime("A001", 20, 26.25m, 46, 9.5m, 60, 80)),
        new StatsRow("A002", "小華,\"阿華\"", new MonthOvertime("A002", 0, 0, 46)),
    ];

    [Fact]
    public void ToCsv_HeaderRowsTwoDecimalsAndOverFlag()
    {
        var csv = StatsController.ToCsv(Rows(), new PassThroughLocalizer());
        var lines = csv.Split("\r\n");
        Assert.Equal("工號,姓名,固定加班,登記加班,國定假日,合計,上限,異常上限,最終上限,狀態", lines[0]);
        Assert.Equal("A001,小明,20,26.25,9.5,55.75,46,60,80,超過上限", lines[1]);
        Assert.Equal("A002,\"小華,\"\"阿華\"\"\",0,0,0,0,46,60,80,", lines[2]);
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
            Assert.Equal("Employee no.,Name,Fixed overtime,Registered overtime,Public holidays,Total,Limit,Abnormal limit,Final limit,Status", lines[0]);
            Assert.Equal("A001,小明,20,26.25,9.5,55.75,46,60,80,Over limit", lines[1]);
            Assert.Equal("A002,\"小華,\"\"阿華\"\"\",0,0,0,0,46,60,80,", lines[2]);
        }
        finally { CultureInfo.CurrentUICulture = old; }
    }

    [Fact]
    public void ToCsv_狀態依等級_上限內留空()
    {
        StatsRow[] rows =
        [
            new("A001", "小明", new MonthOvertime("A001", 0, 46, 46, 0, 60, 80)),     // 剛好等於上限
            new("A002", "小華", new MonthOvertime("A002", 0, 60.5m, 46, 0, 60, 80)),  // 超過異常
            new("A003", "小美", new MonthOvertime("A003", 0, 81, 46, 0, 60, 80)),     // 超過最終
        ];
        var lines = StatsController.ToCsv(rows, new PassThroughLocalizer()).Split("\r\n");
        Assert.Equal("A001,小明,0,46,0,46,46,60,80,", lines[1]);
        Assert.Equal("A002,小華,0,60.5,0,60.5,46,60,80,超過異常", lines[2]);
        Assert.Equal("A003,小美,0,81,0,81,46,60,80,超過最終", lines[3]);
    }
}
