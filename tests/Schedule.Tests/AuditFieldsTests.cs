using Schedule.Web.Services;

namespace Schedule.Tests;

public class AuditFieldsTests
{
    [Theory]
    [InlineData("note", "備註")]
    [InlineData("emp_no", "工號")]
    [InlineData("start_time", "開始")]
    [InlineData("end_time", "結束")]
    [InlineData("break_minutes", "休息分鐘")]
    [InlineData("work_date", "日期")]
    [InlineData("start_date", "開始日期")]
    [InlineData("end_date", "結束日期")]
    public void 欄名對照成中文(string column, string label) => Assert.Equal(label, AuditFields.Label(column, new PassThroughLocalizer()));

    [Fact]
    public void 對照不到的欄名回_null_畫面照原樣顯示() => Assert.Null(AuditFields.Label("some_unknown_column", new PassThroughLocalizer()));

    [Fact]
    public void 所有稽核欄位都有中文名()
    {
        // 稽核的實體（標了 IAudited）的標量欄位，除了不記的時間戳記，都要有對照
        foreach (var col in new[] { "id", "emp_no", "work_date", "start_date", "start_time", "end_date", "end_time", "break_minutes", "note", "leave_code",
                     "item_code", "line_code", "equipment_code", "description", "task_id", "content", "crew_code", "shift_code",
                     "attendance_code", "is_manual" })
            Assert.False(string.IsNullOrEmpty(AuditFields.Label(col, new PassThroughLocalizer())), col);
        foreach (var col in AuditFields.Columns)
            Assert.False(string.IsNullOrEmpty(AuditFields.Label(col, new PassThroughLocalizer())), col);
    }

    [Fact]
    public void 加班的note叫加班原因_其他表叫備註()
    {
        Assert.Equal("加班原因", AuditFields.Label("note", new PassThroughLocalizer(), "overtimes"));
        Assert.Equal("備註", AuditFields.Label("note", new PassThroughLocalizer(), "leaves"));
        Assert.Equal("備註", AuditFields.Label("note", new PassThroughLocalizer()));
    }
}
