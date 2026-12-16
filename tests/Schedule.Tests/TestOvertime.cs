using Schedule.Web.Data.Entities;

namespace Schedule.Tests;

/// <summary>測試用：建一筆加班，開始日期預設是所屬日（加偏移天數），結束不晚於開始就算隔天。</summary>
public static class TestOvertime
{
    public static Overtime Make(string emp, DateOnly workDate, TimeOnly start, TimeOnly end, int breakMinutes = 0, int startOffsetDays = 0)
    {
        var startDate = workDate.AddDays(startOffsetDays);
        return new Overtime
        {
            EmpNo = emp, WorkDate = workDate,
            StartDate = startDate, StartTime = start,
            EndDate = end <= start ? startDate.AddDays(1) : startDate, EndTime = end,
            BreakMinutes = breakMinutes,
        };
    }
}
