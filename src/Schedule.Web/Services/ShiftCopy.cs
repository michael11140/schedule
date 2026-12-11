using Schedule.Web.Areas.Admin.Controllers;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>由既有班別產生表單值（純函式，不碰資料庫）。</summary>
public static class ShiftCopy
{
    public const string NameSuffix = "（複製）"; // i18n-skip：寫進資料庫的班別名稱

    /// <summary>編輯用：原班別所有欄位照搬。</summary>
    public static ShiftInput ToInput(ShiftType s) => new()
    {
        Code = s.Code, Name = s.Name, NameEn = s.NameEn, ShortName = s.ShortName,
        AttendStart = s.AttendStart, AttendEnd = s.AttendEnd, RegularStart = s.RegularStart, RegularEnd = s.RegularEnd,
        FixedOtStart = s.FixedOtStart, FixedOtEnd = s.FixedOtEnd,
        Break1Start = s.Break1Start, Break1End = s.Break1End, Break2Start = s.Break2Start, Break2End = s.Break2End,
        MonthlyOtCap = s.MonthlyOtCap, AbnormalOtCap = s.AbnormalOtCap, FinalOtCap = s.FinalOtCap,
DailyHourCap = s.DailyHourCap, WorksOnHolidays = s.WorksOnHolidays,
        Color = s.Color, IsActive = s.IsActive,
    };

    /// <summary>複製用：新增頁的初值。代碼留空、名稱加「（複製）」，其餘照搬；回傳全新物件。</summary>
    public static ShiftInput FromShift(ShiftType s)
    {
        var i = ToInput(s);
        i.IsNew = true;
        i.Code = "";
        i.Name = s.Name + NameSuffix;
        return i;
    }
}
