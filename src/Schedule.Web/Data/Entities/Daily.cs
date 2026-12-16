namespace Schedule.Web.Data.Entities;

/// <summary>個人出勤：每人每天一筆。</summary>
public class Attendance : IAudited
{
    public string EmpNo { get; set; } = "";
    public DateOnly WorkDate { get; set; }
    public string CrewCode { get; set; } = "";
    /// <summary>上班日的班別時段；休息日為 null。</summary>
    public string? ShiftCode { get; set; }
    public string AttendanceCode { get; set; } = Codes.Attendance.Work;
    /// <summary>手動改過：重算班表時不覆蓋。</summary>
    public bool IsManual { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Employee? Employee { get; set; }
    public Crew? Crew { get; set; }
    public ShiftType? Shift { get; set; }
    public AttendanceType? Type { get; set; }
    public List<Overtime> Overtimes { get; set; } = [];
    public List<Leave> Leaves { get; set; } = [];
    public List<DailyBreak> Breaks { get; set; } = [];
}

/// <summary>
/// 加班紀錄：一天可以有多段。WorkDate 是所屬出勤日（月合計、國定假日、每日上限都以它為準）；
/// 實際區間是 StartDate+StartTime ～ EndDate+EndTime（可以跨夜，開始日期在 WorkDate 前一天～後一天，最長 24 小時）。
/// </summary>
public class Overtime : IAudited
{
    public int Id { get; set; }
    public string EmpNo { get; set; } = "";
    public DateOnly WorkDate { get; set; }
    public DateOnly StartDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public DateOnly EndDate { get; set; }
    public TimeOnly EndTime { get; set; }
    /// <summary>區間裡的休息分鐘數（15 分鐘為單位）；加班時數＝區間－休息。舊資料、工作分配自動報的加班是 0。</summary>
    public int BreakMinutes { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Attendance? Attendance { get; set; }
}

public class Leave : IAudited
{
    public int Id { get; set; }
    public string EmpNo { get; set; } = "";
    public DateOnly WorkDate { get; set; }
    public string LeaveCode { get; set; } = "";
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Attendance? Attendance { get; set; }
    public LeaveType? LeaveType { get; set; }
}

/// <summary>工作安排（資料表 tasks；類別名避開 System.Threading.Tasks.Task）。</summary>
public class WorkTask : IAudited
{
    public int Id { get; set; }
    /// <summary>所屬的出勤日（分配表的哪一天）。</summary>
    public DateOnly WorkDate { get; set; }
    /// <summary>開始、結束日期與時間都空白 = 整個班；否則四個都要有（開始日期在 WorkDate 前一天～後一天，最長 24 小時）。</summary>
    public DateOnly? StartDate { get; set; }
    public TimeOnly? StartTime { get; set; }
    public DateOnly? EndDate { get; set; }
    public TimeOnly? EndTime { get; set; }
    public string ItemCode { get; set; } = "";
    public string? LineCode { get; set; }
    /// <summary>必須屬於 LineCode 那條產線（複合外鍵）。</summary>
    public string? EquipmentCode { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public TaskItem? Item { get; set; }
    public Line? Line { get; set; }
    public Equipment? Equipment { get; set; }
    public List<TaskAssignee> Assignees { get; set; } = [];
}

public class TaskAssignee : IAudited
{
    public int TaskId { get; set; }
    public string EmpNo { get; set; } = "";

    public WorkTask? Task { get; set; }
    public Employee? Employee { get; set; }
}

public class DailyNote : IAudited
{
    public DateOnly WorkDate { get; set; }
    public string Content { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// 標記介面：實作它的實體，新增、修改、刪除都會寫進修改歷史（audit_logs）。
/// 只認這個介面（白名單），沒標記的資料表不記。
/// </summary>
public interface IAudited;

/// <summary>每日休息：某人某天的一段休息時間（結束早於開始代表跨夜）。</summary>
public class DailyBreak : IAudited
{
    public int Id { get; set; }
    public string EmpNo { get; set; } = "";
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Attendance? Attendance { get; set; }
}

/// <summary>修改歷史：誰在什麼時候對哪一筆資料做了什麼。</summary>
public class AuditLog
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    /// <summary>操作者帳號；沒有登入者（背景作業、系統自動）記 system。</summary>
    public string Username { get; set; } = "";
    public string TableName { get; set; } = "";
    public string RecordKey { get; set; } = "";
    /// <summary>C 新增、U 修改、D 刪除。</summary>
    public string Action { get; set; } = "";
    /// <summary>給人看的一句話，例如「小明 2026-12-07 加班 18:00–20:00」。</summary>
    public string Display { get; set; } = "";
    /// <summary>修改前內容（JSON）；新增時為 null。</summary>
    public string? Before { get; set; }
    /// <summary>修改後內容（JSON）；刪除時為 null。</summary>
    public string? After { get; set; }
}
