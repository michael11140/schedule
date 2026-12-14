namespace Schedule.Web.Data.Entities;

/// <summary>班別時段：幾點到幾點上班（例如日班、夜班）。</summary>
public class ShiftType
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameEn { get; set; }
    /// <summary>月班表格子顯示的字（1～2 字，例如 日、夜）；空白時用名稱第一個字。</summary>
    public string? ShortName { get; set; }
    public TimeOnly AttendStart { get; set; }
    public TimeOnly AttendEnd { get; set; }
    public TimeOnly RegularStart { get; set; }
    public TimeOnly RegularEnd { get; set; }
    public TimeOnly? FixedOtStart { get; set; }
    public TimeOnly? FixedOtEnd { get; set; }
    public TimeOnly? Break1Start { get; set; }
    public TimeOnly? Break1End { get; set; }
    public TimeOnly? Break2Start { get; set; }
    public TimeOnly? Break2End { get; set; }
    public decimal MonthlyOtCap { get; set; } = 46;
    /// <summary>異常上限：月加班超過這個時數算「超過異常」（只提醒，不擋）。</summary>
    public decimal AbnormalOtCap { get; set; } = 60;
    /// <summary>最終上限：月加班超過這個時數算「超過最終」（只提醒，不擋）。</summary>
    public decimal FinalOtCap { get; set; } = 80;
    /// <summary>每天工時上限（上班時數扣休息＋加班），超過時登記加班會提醒。</summary>
    public decimal DailyHourCap { get; set; } = 12;
    /// <summary>國定假日要不要出勤：false＝國定假日那天放假（例如常日班）；true＝照常上班，當天工作時數超過 8 小時的部分算加班。</summary>
    public bool WorksOnHolidays { get; set; } = true;
    public string Color { get; set; } = "#CCCCCC";
    public bool IsActive { get; set; } = true;
}

/// <summary>班組（含排法）：一起上班、一起休息的一群人。</summary>
public class Crew
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string RuleType { get; set; } = Codes.RuleType.Cycle;
    /// <summary>循環的第 1 段第 1 天；WEEKLY 時為 null。</summary>
    public DateOnly? AnchorDate { get; set; }
    public bool IsActive { get; set; } = true;

    public List<CrewSegment> Segments { get; set; } = [];
}

/// <summary>班組分段：上班或休息、幾天。</summary>
public class CrewSegment
{
    public string CrewCode { get; set; } = "";
    public short Seq { get; set; }
    public string Kind { get; set; } = Codes.SegmentKind.Work;
    public short Days { get; set; }

    public Crew? Crew { get; set; }
}

/// <summary>國定假日。那天要不要上班由班別的 WorksOnHolidays 決定。</summary>
public class Holiday
{
    public DateOnly HolidayDate { get; set; }
    public string Name { get; set; } = "";
}

public class Employee
{
    public string EmpNo { get; set; } = "";
    public string Name { get; set; } = "";
    public string EmpType { get; set; } = Codes.EmpType.ATeam;
    public bool IsActive { get; set; } = true;
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<EmployeeCrew> CrewPeriods { get; set; } = [];
}

/// <summary>人員班組期間：某人從哪天到哪天屬於哪個班組、上哪個班別時段。</summary>
public class EmployeeCrew
{
    public string EmpNo { get; set; } = "";
    public DateOnly StartDate { get; set; }
    /// <summary>null = 到現在仍有效。</summary>
    public DateOnly? EndDate { get; set; }
    public string CrewCode { get; set; } = "";
    public string ShiftCode { get; set; } = "";
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }

    public Employee? Employee { get; set; }
    public Crew? Crew { get; set; }
    public ShiftType? Shift { get; set; }

    public bool Covers(DateOnly date) => StartDate <= date && (EndDate is null || date <= EndDate);
}
