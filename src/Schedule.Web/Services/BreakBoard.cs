using Microsoft.EntityFrameworkCore;
using Schedule.Web.Controllers;
using Schedule.Web.Data;

namespace Schedule.Web.Services;

/// <summary>
/// 分配表上的一塊休息：Top、Height 是佔整條時間軸的百分比；Start、End 是時間軸上的分鐘（和表格的 data-start 同一條軸，跨夜會超過 1440）。
/// </summary>
public record BreakBlock(int Id, double Top, double Height, int Start, int End, string Time);

/// <summary>
/// 一個人這天的休息：休息塊、是否已調整（跟班別預排不同）、違反休息規則的時段（HH:mm–HH:mm，只提醒）、
/// 畫在時間軸上的「連續工作沒休息」整段（ViolationBlocks，Id 固定 0，Time 是工作時數如「4.5」）。
/// </summary>
public record PersonBreaks(List<BreakBlock> Blocks, bool Adjusted, List<string> Violations, List<BreakBlock> ViolationBlocks);

/// <summary>分配表上每個人的每日休息顯示資料（只讀 daily_breaks 畫畫面，不參與任何時數計算）。</summary>
public static class BreakBoard
{
    /// <summary>每個人（工號）的休息；沒有出勤資料的人不在結果裡。</summary>
    public static async Task<Dictionary<string, PersonBreaks>> LoadAsync(AppDbContext db, DateOnly day, IReadOnlyList<TaskShiftGroup> groups)
    {
        var emps = groups.SelectMany(g => g.People).Select(p => p.EmpNo).ToList();
        if (emps.Count == 0) return [];
        var shifts = await db.ShiftTypes.AsNoTracking().ToDictionaryAsync(s => s.Code);
        var attendances = await db.Attendances.AsNoTracking()
            .Where(a => a.WorkDate == day && emps.Contains(a.EmpNo))
            .Include(a => a.Overtimes).Include(a => a.Leaves).Include(a => a.Breaks)
            .AsSplitQuery()
            .ToDictionaryAsync(a => a.EmpNo);

        var result = new Dictionary<string, PersonBreaks>();
        foreach (var g in groups)
        {
            var window = new TimeSpanOnShift(g.Start, g.Start + g.Hours.Count * 60);
            foreach (var p in g.People)
            {
                if (!attendances.TryGetValue(p.EmpNo, out var a) || a.ShiftCode is not { } code || !shifts.TryGetValue(code, out var shift)) continue;
                var spans = a.Breaks.OrderBy(b => b.StartTime).ThenBy(b => b.Id)
                    .Select(b => (Row: b, Span: TaskTimeline.Span(shift, b.StartTime, b.EndTime))).ToList();
                var blocks = spans
                    .Select(x =>
                    {
                        var (top, height) = TaskTimeline.Percent(window, x.Span);
                        return new BreakBlock(x.Row.Id, top, height, x.Span.Start, x.Span.End, TaskTimeline.TimeText(x.Row.StartTime, x.Row.EndTime));
                    })
                    .Where(b => b.Height > 0)
                    .ToList();
                var work = BreakRule.WorkWindows(shift, a.Overtimes, a.Leaves);
                var violations = BreakRule.Check(work, spans.Select(x => x.Span))
                    .Select(v => $"{TaskTimeline.At(v.Start):HH\\:mm}–{TaskTimeline.At(v.End):HH\\:mm}")
                    .ToList();
                // 畫面上畫整段連續沒休息的工作；Time＝工作時數（例如「4.5」），起訖放在滑鼠提示
                var violationBlocks = BreakRule.LongStretches(work, spans.Select(x => x.Span))
                    .Select(x =>
                    {
                        var (top, height) = TaskTimeline.Percent(window, x.Span);
                        var hours = (x.WorkMinutes / 60.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
                        return new BreakBlock(0, top, height, x.Span.Start, x.Span.End, hours);
                    })
                    .Where(b => b.Height > 0)
                    .ToList();
                result[p.EmpNo] = new PersonBreaks(blocks, BreakPlan.IsAdjusted(shift, a.Breaks), violations, violationBlocks);
            }
        }
        return result;
    }
}
