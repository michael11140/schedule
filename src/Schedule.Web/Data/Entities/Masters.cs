namespace Schedule.Web.Data.Entities;

/// <summary>帳號等級常數（資料表 users.role）。</summary>
public static class Roles
{
    public const short Super = 1;
    public const short Admin = 2;
    public const short Editor = 3;
}

public class User
{
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public DateTime? LastLoginAt { get; set; }
    /// <summary>帳號等級（見 <see cref="Roles"/>）：超級管理者可以新增帳號、重設別人的密碼。第一組管理員是超級管理者，之後新增的先一律是管理者。</summary>
    public short Role { get; set; } = Roles.Admin;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}

/// <summary>出勤狀態：WORK / OFF / HOLIDAY / OT / LEAVE，以後可新增。</summary>
public class AttendanceType
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameEn { get; set; }
    public bool IsWorking { get; set; }
    public string Color { get; set; } = "#FFFFFF";
}

/// <summary>假別：特休、病假…，每種有自己的顏色，月班表用來塗請假的時段。</summary>
public class LeaveType
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameEn { get; set; }
    /// <summary>整天請假時格子裡顯示的字；空白 = 名稱第一個字。</summary>
    public string? ShortName { get; set; }
    public string Color { get; set; } = "#F4B084";
    public bool IsActive { get; set; } = true;
}

public class TaskCategory
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameEn { get; set; }
    public string Color { get; set; } = "#CCCCCC";
    public bool IsActive { get; set; } = true;

    public List<TaskItem> Items { get; set; } = [];
}

public class TaskItem
{
    public string Code { get; set; } = "";
    public string CategoryCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameEn { get; set; }
    public bool IsActive { get; set; } = true;

    public TaskCategory? Category { get; set; }
    /// <summary>可用的機台類型；沒有任何一筆 = 通用項目。</summary>
    public List<TaskItemEquipType> EquipTypes { get; set; } = [];
}

/// <summary>工作項目可以在哪些機台類型上做（多對多，機台類型是文字）。</summary>
public class TaskItemEquipType
{
    public string ItemCode { get; set; } = "";
    public string EquipType { get; set; } = "";

    public TaskItem? Item { get; set; }
}

public class Line
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameEn { get; set; }
    public string? Area { get; set; }
    public bool IsActive { get; set; } = true;

    public List<Equipment> Equipments { get; set; } = [];
}

public class Equipment
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameEn { get; set; }
    public string LineCode { get; set; } = "";
    public string? EquipType { get; set; }
    public bool IsActive { get; set; } = true;

    public Line? Line { get; set; }
}
