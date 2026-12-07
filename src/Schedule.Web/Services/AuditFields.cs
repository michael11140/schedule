namespace Schedule.Web.Services;

/// <summary>修改歷史畫面用：資料庫欄位名 → 中文欄名（中文原文，畫面用 L[] 翻譯）。資料庫存的 JSON 不變。</summary>
public static class AuditFields
{
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["id"] = "編號",
        ["emp_no"] = "工號",
        ["work_date"] = "日期",
        ["start_time"] = "開始",
        ["end_time"] = "結束",
        ["break_minutes"] = "休息分鐘",
        ["note"] = "備註",
        ["leave_code"] = "假別",
        ["item_code"] = "工作項目",
        ["line_code"] = "產線",
        ["equipment_code"] = "機台",
        ["description"] = "說明",
        ["task_id"] = "工作編號",
        ["content"] = "內容",
        ["crew_code"] = "班組",
        ["shift_code"] = "班別時段",
        ["attendance_code"] = "出勤類別",
        ["is_manual"] = "手動調整",
    };

    /// <summary>欄位的中文名；對照不到回 null（畫面照原樣顯示欄名）。</summary>
    public static string? Label(string column) => Labels.GetValueOrDefault(column);

    /// <summary>所有有對照的欄名（測試用）。</summary>
    public static IEnumerable<string> Columns => Labels.Keys;

    /// <summary>所有中文名（補英文翻譯用）。</summary>
    public static IEnumerable<string> AllLabels => Labels.Values.Distinct();
}
