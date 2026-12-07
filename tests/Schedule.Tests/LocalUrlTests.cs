using Schedule.Web.Services;

namespace Schedule.Tests;

public class LocalUrlTests
{
    [Theory]
    [InlineData("/Overtime?month=2026-12", "/Overtime?month=2026-12")]
    [InlineData("/", "/")]
    [InlineData("/Admin/Users", "/Admin/Users")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("https://evil.example/x", "/")]
    [InlineData("//evil.example/x", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("javascript:alert(1)", "/")]
    [InlineData("Overtime", "/")]
    [InlineData("/a\r\nb", "/")]
    public void Safe_只接受站內網址(string? input, string expected) => Assert.Equal(expected, LocalUrl.Safe(input));

    [Theory]
    [InlineData("en", "en")]
    [InlineData("EN", "en")]
    [InlineData("zh-tw", "zh-TW")]
    [InlineData("fr", null)]
    [InlineData(null, null)]
    public void NormalizeCulture_只接受支援的語言(string? input, string? expected) => Assert.Equal(expected, LocalUrl.NormalizeCulture(input));
}
