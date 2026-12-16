using Microsoft.Extensions.Localization;

namespace Schedule.Web.Services;

/// <summary>修改歷史畫面用：資料庫欄位名 → 欄名（依介面語言）。資料庫存的 JSON 不變。</summary>
public static class AuditFields
{
    /// <summary>所有有對照的欄位名（測試用）。</summary>
    public static readonly IReadOnlyList<string> Columns =
    [
        "id", "emp_no", "work_date", "start_date", "start_time", "end_date", "end_time", "break_minutes", "note", "leave_code", "item_code",
        "line_code", "equipment_code", "description", "task_id", "content", "crew_code", "shift_code", "attendance_code", "is_manual",
    ];

    /// <summary>欄位的顯示名；對照不到回 null（畫面照原樣顯示欄名）。加班的 note 叫「加班原因」，其他表叫「備註」。</summary>
    public static string? Label(string column, IStringLocalizer L, string? table = null) => column switch
    {
        "id" => L["編號"].Value,
        "emp_no" => L["工號"].Value,
        "work_date" => L["日期"].Value,
        "start_date" => L["開始日期"].Value,
        "start_time" => L["開始"].Value,
        "end_date" => L["結束日期"].Value,
        "end_time" => L["結束"].Value,
        "break_minutes" => L["休息分鐘"].Value,
        "note" when table == "overtimes" => L["加班原因"].Value,
        "note" => L["備註"].Value,
        "leave_code" => L["假別"].Value,
        "item_code" => L["工作項目"].Value,
        "line_code" => L["產線"].Value,
        "equipment_code" => L["機台"].Value,
        "description" => L["說明"].Value,
        "task_id" => L["工作編號"].Value,
        "content" => L["內容"].Value,
        "crew_code" => L["班組"].Value,
        "shift_code" => L["班別時段"].Value,
        "attendance_code" => L["出勤類別"].Value,
        "is_manual" => L["手動調整"].Value,
        _ => null,
    };
}
