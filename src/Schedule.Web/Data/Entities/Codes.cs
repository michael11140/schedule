namespace Schedule.Web.Data.Entities;

/// <summary>資料庫裡固定使用的代碼值。</summary>
public static class Codes
{
    public static class RuleType
    {
        public const string Cycle = "CYCLE";    // 循環：依起算日
        public const string Weekly = "WEEKLY";  // 跟隨星期：第 1 天 = 星期一
    }

    public static class SegmentKind
    {
        public const string Work = "WORK";
        public const string Off = "OFF";
    }

    public static class HolidayKind
    {
        public const string Holiday = "HOLIDAY"; // 放假
        public const string Makeup = "MAKEUP";   // 補班
    }

    /// <summary>系統排班會用到的出勤狀態（attendance_types 的內建資料）。</summary>
    public static class Attendance
    {
        public const string Work = "WORK";
        public const string Off = "OFF";
        public const string Holiday = "HOLIDAY";
        public const string Overtime = "OT";
        public const string Leave = "LEAVE";
    }

    public static class EmpType
    {
        public const string DL = "DL";
        public const string IDL = "IDL";
        public const string ATeam = "A-TEAM";
        public static readonly string[] All = [DL, IDL, ATeam];
    }
}
