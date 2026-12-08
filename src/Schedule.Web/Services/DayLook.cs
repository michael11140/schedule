using Microsoft.Extensions.Localization;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>一天的出勤在畫面上的樣子：格子裡的字、完整名稱、底色。</summary>
public record DayLook(string Short, string Name, string Color)
{
    /// <summary>
    /// 上班日跟著班別時段（名稱第一個字、班別設定的顏色）；
    /// 其他狀態（休、國定假日、休息日加班、請假）用出勤狀態設定的顏色。
    /// </summary>
    public static DayLook Of(Attendance a,
        IReadOnlyDictionary<string, ShiftType> shifts,
        IReadOnlyDictionary<string, AttendanceType> types, IStringLocalizer L)
    {
        if (a.AttendanceCode == Codes.Attendance.Work && a.ShiftCode is { } s && shifts.TryGetValue(s, out var shift))
        {
            var shiftName = LocalizedName.Of(shift);
            return new DayLook(string.IsNullOrWhiteSpace(shift.ShortName) ? First(shiftName) : shift.ShortName,
                shiftName, shift.Color);
        }

        var type = types.GetValueOrDefault(a.AttendanceCode);
        var name = LocalizedName.Of(type, a.AttendanceCode);
        var text = a.AttendanceCode switch
        {
            Codes.Attendance.Off => L["休"].Value,
            Codes.Attendance.Holiday => L["國"].Value,
            Codes.Attendance.Overtime => L["加"].Value,
            Codes.Attendance.Leave => L["假"].Value,
            _ => First(name)
        };
        return new DayLook(text, name, type?.Color ?? "#FFFFFF");
    }

    private static string First(string s) => string.IsNullOrEmpty(s) ? "?" : s[..1];
}
