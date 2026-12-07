using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Tests;

public class AuditDiffTests
{
    private static Dictionary<string, object?> Ot(TimeOnly start, DateTime updated, string? note = null) => new()
    {
        ["id"] = 7,
        ["emp_no"] = "T001",
        ["work_date"] = new DateOnly(2026, 12, 7),
        ["start_time"] = start,
        ["end_time"] = new TimeOnly(20, 0),
        ["note"] = note,
        ["created_at"] = new DateTime(2026, 12, 1),
        ["updated_at"] = updated,
    };

    [Fact]
    public void 新增_整筆內容_拿掉建立與更新時間_日期時間轉成固定格式()
    {
        var snap = AuditDiff.Snapshot(Ot(new TimeOnly(18, 0), DateTime.UtcNow));
        Assert.False(snap.ContainsKey("created_at"));
        Assert.False(snap.ContainsKey("updated_at"));
        Assert.Equal("2026-12-07", snap["work_date"]);
        Assert.Equal("18:00", snap["start_time"]);
        Assert.Equal("20:00", snap["end_time"]);
        Assert.Null(snap["note"]);
        Assert.Equal(7, snap["id"]);
    }

    [Fact]
    public void 修改_只列有變的欄位()
    {
        var before = Ot(new TimeOnly(18, 0), new DateTime(2026, 12, 1), "舊");
        var after = Ot(new TimeOnly(17, 15), new DateTime(2026, 12, 7), "舊");

        var diff = AuditDiff.Build(before, after);

        Assert.NotNull(diff);
        Assert.Equal(["start_time"], diff.Value.Before.Keys);
        Assert.Equal("18:00", diff.Value.Before["start_time"]);
        Assert.Equal("17:15", diff.Value.After["start_time"]);
    }

    [Fact]
    public void 修改_多個欄位都變_備註從空白變有值()
    {
        var diff = AuditDiff.Build(Ot(new TimeOnly(18, 0), DateTime.UtcNow), Ot(new TimeOnly(19, 0), DateTime.UtcNow, "加急"));

        Assert.NotNull(diff);
        Assert.Equal(["note", "start_time"], diff.Value.After.Keys.Order());
        Assert.Null(diff.Value.Before["note"]);
        Assert.Equal("加急", diff.Value.After["note"]);
    }

    [Fact]
    public void 只有UpdatedAt變_不產生紀錄()
    {
        var before = Ot(new TimeOnly(18, 0), new DateTime(2026, 12, 1));
        var after = Ot(new TimeOnly(18, 0), new DateTime(2026, 12, 7));
        Assert.Null(AuditDiff.Build(before, after));
    }

    [Fact]
    public void 完全沒變_不產生紀錄()
    {
        var v = Ot(new TimeOnly(18, 0), DateTime.UtcNow);
        Assert.Null(AuditDiff.Build(v, new Dictionary<string, object?>(v)));
    }

    [Fact]
    public void 刪除_完整內容保留()
    {
        var snap = AuditDiff.Snapshot(Ot(new TimeOnly(18, 0), DateTime.UtcNow, "備註"));
        Assert.Equal(6, snap.Count);   // id, emp_no, work_date, start_time, end_time, note
        Assert.Equal("備註", snap["note"]);
    }

    [Fact]
    public void 主鍵用直線串起來_日期與時間固定格式()
    {
        Assert.Equal("42", AuditDiff.KeyOf([42]));
        Assert.Equal("T001|2026-12-07", AuditDiff.KeyOf(["T001", new DateOnly(2026, 12, 7)]));
        Assert.Equal("3|T001", AuditDiff.KeyOf([3, "T001"]));
        Assert.Equal("18:05", AuditDiff.KeyOf([new TimeOnly(18, 5)]));
    }

    [Fact]
    public void 可讀文字_員工改名後仍看得懂_沒有名字用工號()
    {
        var snap = AuditDiff.Snapshot(Ot(new TimeOnly(18, 0), DateTime.UtcNow));
        Assert.Equal("加班 小明 2026/12/07 18:00–20:00", AuditDiff.Display("overtimes", snap, "小明"));
        Assert.Equal("加班 T001 2026/12/07 18:00–20:00", AuditDiff.Display("overtimes", snap, null));
    }

    [Fact]
    public void 可讀文字_各種資料表()
    {
        var leave = new Dictionary<string, object?>
        {
            ["emp_no"] = "T001", ["work_date"] = "2026-12-08", ["leave_code"] = "SICK", ["start_time"] = "08:00", ["end_time"] = "17:00"
        };
        Assert.Equal("請假 小明 2026/12/08 SICK 08:00–17:00", AuditDiff.Display("leaves", leave, "小明"));
        Assert.Equal("每日備註 2026/12/08", AuditDiff.Display("daily_notes", new Dictionary<string, object?> { ["work_date"] = "2026-12-08" }, null));
        Assert.Equal("出勤 小明 2026/12/08 OFF",
            AuditDiff.Display("attendances", new Dictionary<string, object?> { ["emp_no"] = "T001", ["work_date"] = "2026-12-08", ["attendance_code"] = "OFF" }, "小明"));
    }

    [Fact]
    public void 可讀文字_工作顯示名稱_沒有名稱的略過()
    {
        var task = new Dictionary<string, object?>
        {
            ["work_date"] = "2026-12-07", ["start_time"] = "17:35", ["end_time"] = "21:55",
            ["line_code"] = "L1", ["equipment_code"] = "M1", ["item_code"] = "CLEAN"
        };
        Assert.Equal("工作 2026/12/07 17:35–21:55 一線・一號機・清潔",
            AuditDiff.Display("tasks", task, null, AuditDiff.JoinNames("一線", "一號機", "清潔")));
        Assert.Equal("工作 2026/12/07 17:35–21:55 一線・清潔",
            AuditDiff.Display("tasks", task, null, AuditDiff.JoinNames("一線", null, "清潔")));
        // 沒給名稱時退回代碼（舊程式路徑）
        Assert.Equal("工作 2026/12/07 17:35–21:55 L1・M1・CLEAN", AuditDiff.Display("tasks", task, null));
        var whole = new Dictionary<string, object?> { ["work_date"] = "2026-12-07", ["item_code"] = "CLEAN" };
        Assert.Equal("工作 2026/12/07 （整個班） 清潔", AuditDiff.Display("tasks", whole, null, "清潔"));
    }

    [Fact]
    public void 產生班表摘要_格式()
    {
        var log = AuditDiff.GenerateSummary("小華", new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31), 10, 2, 1);
        Assert.Equal("attendances", log.TableName);
        Assert.Equal("C", log.Action);
        Assert.Equal("generate:2026-12-01~2027-01-31", log.RecordKey);
        Assert.Equal("產生班表 2026/12/01–2027/01/31", log.Display);
        Assert.Equal("小華", log.Username);
        Assert.Contains("\"inserted\":10", log.After);
        Assert.Null(log.Before);
    }

    [Fact]
    public void AuditScope_Suppress可巢狀_Dispose後恢復()
    {
        var scope = new AuditScope(() => "小華");
        Assert.False(scope.IsSuppressed);
        var a = scope.Suppress();
        var b = scope.Suppress();
        Assert.True(scope.IsSuppressed);
        b.Dispose();
        b.Dispose();   // 重複 Dispose 不會多扣
        Assert.True(scope.IsSuppressed);
        a.Dispose();
        Assert.False(scope.IsSuppressed);
        Assert.Equal("小華", scope.UserName);
        Assert.Equal("system", new AuditScope().UserName);
        Assert.Equal("system", new AuditScope(() => null).UserName);
    }

    [Fact]
    public void 標記介面_剛好七種實體_AuditLog不可標記()
    {
        var marked = typeof(IAudited).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IAudited).IsAssignableFrom(t))
            .Select(t => t.Name).Order().ToArray();

        Assert.Equal(
            new[] { nameof(Attendance), nameof(DailyBreak), nameof(DailyNote), nameof(Leave), nameof(Overtime), nameof(TaskAssignee), nameof(WorkTask) }.Order(),
            marked);
        Assert.False(typeof(IAudited).IsAssignableFrom(typeof(AuditLog)));
    }
}
