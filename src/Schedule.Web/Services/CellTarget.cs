using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>月班表格子點兩下要去哪裡。</summary>
public enum CellTargetKind
{
    /// <summary>那天的每日安排（首頁）。</summary>
    DayTasks,
    /// <summary>新增加班頁（預填他的正常班時段和休息）。</summary>
    NewOvertime
}

public static class CellTarget
{
    /// <summary>
    /// 休假（沒有班）且已登入 → 新增加班；其他一律去每日安排：
    /// 上班、已是休息日加班（OT）、請整天假（LEAVE）不論登入與否，沒登入的休假也是。
    /// </summary>
    public static CellTargetKind For(string attendanceCode, bool isLoggedIn) =>
        isLoggedIn && attendanceCode is Codes.Attendance.Off or Codes.Attendance.Holiday
            ? CellTargetKind.NewOvertime
            : CellTargetKind.DayTasks;
}
