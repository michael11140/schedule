namespace Schedule.Web.Data.Entities;

/// <summary>個人出勤：每人每天一筆。</summary>
public class Attendance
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
}

/// <summary>加班紀錄：一天可以有多段；結束早於開始代表跨夜。</summary>
public class Overtime
{
    public int Id { get; set; }
    public string EmpNo { get; set; } = "";
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    /// <summary>區間裡的休息分鐘數（15 分鐘為單位）；加班時數＝區間－休息。舊資料、工作分配自動報的加班是 0。</summary>
    public int BreakMinutes { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Attendance? Attendance { get; set; }
}

public class Leave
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
public class WorkTask
{
    public int Id { get; set; }
    public DateOnly WorkDate { get; set; }
    /// <summary>開始、結束都空白 = 整個班。</summary>
    public TimeOnly? StartTime { get; set; }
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

public class TaskAssignee
{
    public int TaskId { get; set; }
    public string EmpNo { get; set; } = "";

    public WorkTask? Task { get; set; }
    public Employee? Employee { get; set; }
}

public class DailyNote
{
    public DateOnly WorkDate { get; set; }
    public string Content { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}
