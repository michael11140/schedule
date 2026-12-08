using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Data;

/// <summary>
/// 初始資料：只放系統本身需要的通用分類，隨 migration 一起建立。
/// 班別時段、班組、工作項目等各單位自己的設定，由管理員在「設定」畫面輸入，不寫在程式碼裡。
/// </summary>
public static class SeedData
{
    public static void Apply(ModelBuilder b)
    {
        // 排班程式會用到這五種出勤狀態（Codes.Attendance），所以一定要有
        b.Entity<AttendanceType>().HasData(
            new AttendanceType { Code = Codes.Attendance.Work, Name = "上班", IsWorking = true, Color = "#FFFFFF" }, // i18n-skip：種子資料（資料庫內容）
            new AttendanceType { Code = Codes.Attendance.Off, Name = "輪休", IsWorking = false, Color = "#BFBFBF" }, // i18n-skip：種子資料（資料庫內容）
            new AttendanceType { Code = Codes.Attendance.Holiday, Name = "國定假日", IsWorking = false, Color = "#BFBFBF" }, // i18n-skip：種子資料（資料庫內容）
            new AttendanceType { Code = Codes.Attendance.Overtime, Name = "休息日加班", IsWorking = true, Color = "#C0DD97" }, // i18n-skip：種子資料（資料庫內容）
            new AttendanceType { Code = Codes.Attendance.Leave, Name = "請假", IsWorking = false, Color = "#F4B084" }); // i18n-skip：種子資料（資料庫內容）

        // 常見假別（勞基法的通用分類），管理員可以在「設定 → 假別」改名稱、顏色或新增。
        // 顏色避開班別常用的黃、紫、藍，以及休息的灰、休息日加班的綠。
        b.Entity<LeaveType>().HasData(
            new LeaveType { Code = "ANNUAL", Name = "特休", Color = "#F4B084" }, // i18n-skip：種子資料（資料庫內容）
            new LeaveType { Code = "PERSONAL", Name = "事假", Color = "#EF9A9A" }, // i18n-skip：種子資料（資料庫內容）
            new LeaveType { Code = "SICK", Name = "病假", Color = "#F8BBD0" }, // i18n-skip：種子資料（資料庫內容）
            new LeaveType { Code = "OFFICIAL", Name = "公假", Color = "#D7B899" }, // i18n-skip：種子資料（資料庫內容）
            new LeaveType { Code = "LEAVE", Name = "其他假", ShortName = "假", Color = "#BCAAA4" }); // i18n-skip：種子資料（資料庫內容）
    }
}
