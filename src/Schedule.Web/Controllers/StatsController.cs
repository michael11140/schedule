using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Schedule.Web.Data;
using Schedule.Web.Services;

namespace Schedule.Web.Controllers;

/// <summary>統計頁一列：一個人這個月的加班。</summary>
public record StatsRow(string EmpNo, string Name, MonthOvertime Ot);

public class StatsPageModel
{
    public DateOnly First { get; init; }
    public List<StatsRow> Rows { get; init; } = [];
}

/// <summary>
/// 統計：每月加班表（每人一列：固定、登記、國定假日、合計、上限），可匯出 CSV。
/// 只看不改，不用登入。數字和加班頁的「本月累計」用同一個 OvertimeCalculator.MonthTotals。
/// </summary>
public class StatsController(AppDbContext db, TimeProvider clock, IStringLocalizer<SharedResource> L) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<IActionResult> Index(int? year, int? month) =>
        View(new StatsPageModel { First = FirstOf(year, month), Rows = await LoadRows(FirstOf(year, month)) });

    /// <summary>匯出 CSV（UTF-8 有 BOM，Excel 直接開不會亂碼）。</summary>
    public async Task<IActionResult> Csv(int? year, int? month)
    {
        var first = FirstOf(year, month);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(ToCsv(await LoadRows(first), L))).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"{L["加班統計"].Value}_{first:yyyy-MM}.csv");
    }

    private DateOnly FirstOf(int? year, int? month)
    {
        var y = year ?? Today.Year;
        var m = month is >= 1 and <= 12 ? month.Value : Today.Month;
        return new DateOnly(y is >= 2000 and <= 2100 ? y : Today.Year, m, 1);
    }

    /// <summary>這個月有班表的每個人（含 0 小時的），照工號排。</summary>
    private async Task<List<StatsRow>> LoadRows(DateOnly first)
    {
        var last = first.AddMonths(1).AddDays(-1);
        var attendances = await db.Attendances.Where(a => a.WorkDate >= first && a.WorkDate <= last).ToListAsync();
        var overtimes = await db.Overtimes.Where(o => o.WorkDate >= first && o.WorkDate <= last).ToListAsync();
        var shifts = await db.ShiftTypes.ToDictionaryAsync(s => s.Code);
        var totals = OvertimeCalculator.MonthTotals(attendances, overtimes, shifts, await db.HolidayDatesAsync(first, last));
        var names = await db.Employees.Where(e => totals.Keys.Contains(e.EmpNo)).ToDictionaryAsync(e => e.EmpNo, e => e.Name);
        return totals.Values
            .OrderBy(t => t.EmpNo)
            .Select(t => new StatsRow(t.EmpNo, names.GetValueOrDefault(t.EmpNo, t.EmpNo), t))
            .ToList();
    }

    /// <summary>CSV 內容（不含 BOM）：表頭＋每人一列，時數最多兩位小數，狀態寫「超過上限／超過異常／超過最終」，上限內留空；表頭、狀態依介面語言。</summary>
    public static string ToCsv(IEnumerable<StatsRow> rows, IStringLocalizer L)
    {
        static string H(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string Q(string s) => s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        string[] header = [L["工號"].Value, L["姓名"].Value, L["固定加班"].Value, L["登記加班"].Value, L["國定假日"].Value,
            L["合計"].Value, L["上限"].Value, L["異常上限"].Value, L["最終上限"].Value, L["狀態"].Value];
        var sb = new StringBuilder(string.Join(",", header.Select(Q)) + "\r\n");
        foreach (var r in rows)
            sb.Append(string.Join(",", Q(r.EmpNo), Q(r.Name), H(r.Ot.Fixed), H(r.Ot.Registered), H(r.Ot.Holiday),
                H(r.Ot.Total), H(r.Ot.Cap), H(r.Ot.AbnormalCap), H(r.Ot.FinalCap), Q(L.Text(r.Ot.Level)))).Append("\r\n");
        return sb.ToString();
    }
}
