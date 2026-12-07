using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>修改歷史的純函式：欄位值轉成可存的樣子、算出改了哪些欄位、組主鍵與可讀文字。</summary>
public static class AuditDiff
{
    /// <summary>不進修改歷史的欄位（系統自動維護的時間戳記）。</summary>
    private static readonly HashSet<string> Ignored = ["createdat", "updatedat"];

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static bool IsIgnored(string column) => Ignored.Contains(column.Replace("_", "").ToLowerInvariant());

    /// <summary>日期 yyyy-MM-dd、時間 HH:mm，其他標量原樣；不認得的型別轉成文字。</summary>
    public static object? Normalize(object? v) => v switch
    {
        null => null,
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly t => t.ToString("HH:mm", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
        string or bool or int or long or short or byte or decimal or double or float => v,
        _ => Convert.ToString(v, CultureInfo.InvariantCulture)
    };

    /// <summary>整筆內容（拿掉不記的欄位、值已轉換）。新增、刪除時用。</summary>
    public static Dictionary<string, object?> Snapshot(IEnumerable<KeyValuePair<string, object?>> values) =>
        values.Where(kv => !IsIgnored(kv.Key)).ToDictionary(kv => kv.Key, kv => Normalize(kv.Value));

    /// <summary>
    /// 修改：只留下有變的欄位（改前、改後各一份）。沒有任何欄位變（或只有 UpdatedAt 變）回 null，表示不用記。
    /// </summary>
    public static (Dictionary<string, object?> Before, Dictionary<string, object?> After)? Build(
        IReadOnlyDictionary<string, object?> before, IReadOnlyDictionary<string, object?> after)
    {
        var b = new Dictionary<string, object?>();
        var a = new Dictionary<string, object?>();
        foreach (var (col, newRaw) in after)
        {
            if (IsIgnored(col)) continue;
            var newV = Normalize(newRaw);
            before.TryGetValue(col, out var oldRaw);
            var oldV = Normalize(oldRaw);
            if (Equals(oldV, newV)) continue;
            b[col] = oldV;
            a[col] = newV;
        }
        return a.Count == 0 ? null : (b, a);
    }

    /// <summary>record_key：主鍵值用 | 串起來（日期 yyyy-MM-dd、時間 HH:mm）。</summary>
    public static string KeyOf(IEnumerable<object?> keyValues) =>
        string.Join("|", keyValues.Select(v => Convert.ToString(Normalize(v), CultureInfo.InvariantCulture)));

    public static string ToJson(IReadOnlyDictionary<string, object?> values) => JsonSerializer.Serialize(values, Json);

    /// <summary>產生班表那一筆摘要。</summary>
    public static AuditLog GenerateSummary(string username, DateOnly from, DateOnly to, int inserted, int updated, int deleted) => new()
    {
        Username = username,
        TableName = "attendances",
        RecordKey = $"generate:{from:yyyy-MM-dd}~{to:yyyy-MM-dd}",
        Action = "C",
        Display = $"產生班表 {from:yyyy/MM/dd}–{to:yyyy/MM/dd}",
        After = ToJson(new Dictionary<string, object?> { ["inserted"] = inserted, ["updated"] = updated, ["deleted"] = deleted })
    };

    /// <summary>
    /// 寫入當下的可讀文字（員工改名、資料刪掉以後還看得懂）。
    /// <paramref name="values"/> 是整筆內容（欄位名＝資料庫欄位，值已 <see cref="Normalize"/>）；<paramref name="empName"/> 是員工姓名（沒有就用工號）。
    /// </summary>
    public static string Display(string table, IReadOnlyDictionary<string, object?> values, string? empName, string? taskLabel = null)
    {
        string S(string col) => Convert.ToString(values.GetValueOrDefault(col), CultureInfo.InvariantCulture) ?? "";
        string Date() => S("work_date").Replace('-', '/');
        string Span() => $"{S("start_time")}–{S("end_time")}";
        var who = string.IsNullOrEmpty(empName) ? S("emp_no") : empName;
        var text = table switch
        {
            "overtimes" => $"加班 {who} {Date()} {Span()}",
            "leaves" => $"請假 {who} {Date()} {S("leave_code")} {Span()}",
            "tasks" => $"工作 {Date()} " + (S("start_time") == "" ? "（整個班）" : Span())
                       + (TaskLabel(taskLabel, values) is { Length: > 0 } label ? " " + label : ""),
            "task_assignees" => $"工作 #{S("task_id")} 人員 {who}",
            "daily_notes" => $"每日備註 {Date()}",
            "attendances" => $"出勤 {who} {Date()} {S("attendance_code")}",
            "daily_breaks" => $"休息 {who} {Date()} {Span()}",
            _ => table
        };
        return text.Length <= 200 ? text : text[..200];
    }

    /// <summary>
    /// 工作的名稱文字：產線・機台・工作項目（和分配表色塊同寫法，沒有的略過）。
    /// 每一個名稱沒查到就退回代碼；<paramref name="label"/> 有給就直接用。
    /// </summary>
    public static string TaskLabel(string? label, IReadOnlyDictionary<string, object?> values)
    {
        if (label is not null) return label;
        string[] parts = ["line_code", "equipment_code", "item_code"];
        return string.Join("・", parts
            .Select(c => Convert.ToString(values.GetValueOrDefault(c), CultureInfo.InvariantCulture))
            .Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>名稱組成「產線・機台・工作項目」，空白的略過。</summary>
    public static string JoinNames(params string?[] names) => string.Join("・", names.Where(n => !string.IsNullOrWhiteSpace(n)));
}
