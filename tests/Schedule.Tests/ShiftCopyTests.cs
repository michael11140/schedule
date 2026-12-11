using Schedule.Web.Data.Entities;
using Schedule.Web.Services;
using Xunit;

namespace Schedule.Tests;

public class ShiftCopyTests
{
    private static ShiftType Sample() => new()
    {
        Code = "A", Name = "A 班", NameEn = "Shift A", ShortName = "A",
        AttendStart = new(8, 0), AttendEnd = new(17, 0), RegularStart = new(8, 0), RegularEnd = new(16, 0),
        FixedOtStart = new(16, 0), FixedOtEnd = new(17, 0),
        Break1Start = new(12, 0), Break1End = new(13, 0), Break2Start = new(15, 0), Break2End = new(15, 15),
        MonthlyOtCap = 40, AbnormalOtCap = 55, FinalOtCap = 70, DailyHourCap = 10, WorksOnHolidays = false, Color = "#112233", IsActive = false,
    };

    [Fact]
    public void AllFieldsCopied()
    {
        var s = Sample();
        var i = ShiftCopy.FromShift(s);
        Assert.True(i.IsNew);
        Assert.Equal("Shift A", i.NameEn);
        Assert.Equal("A", i.ShortName);
        Assert.Equal(s.AttendStart, i.AttendStart); Assert.Equal(s.AttendEnd, i.AttendEnd);
        Assert.Equal(s.RegularStart, i.RegularStart); Assert.Equal(s.RegularEnd, i.RegularEnd);
        Assert.Equal(s.FixedOtStart, i.FixedOtStart); Assert.Equal(s.FixedOtEnd, i.FixedOtEnd);
        Assert.Equal(s.Break1Start, i.Break1Start); Assert.Equal(s.Break1End, i.Break1End);
        Assert.Equal(s.Break2Start, i.Break2Start); Assert.Equal(s.Break2End, i.Break2End);
        Assert.Equal(40, i.MonthlyOtCap); Assert.Equal(55, i.AbnormalOtCap); Assert.Equal(70, i.FinalOtCap); Assert.Equal(10, i.DailyHourCap);
        Assert.False(i.WorksOnHolidays); Assert.Equal("#112233", i.Color); Assert.False(i.IsActive);
    }

    [Fact]
    public void CodeBlankAndNameSuffixed()
    {
        var i = ShiftCopy.FromShift(Sample());
        Assert.Equal("", i.Code);
        Assert.Equal("A 班（複製）", i.Name);
    }

    [Fact]
    public void ResultIsIndependentOfSource()
    {
        var s = Sample();
        var i = ShiftCopy.FromShift(s);
        i.Name = "小明班"; i.Color = "#FFFFFF"; i.Break1Start = null; i.MonthlyOtCap = 1;
        Assert.Equal("A", s.Code);
        Assert.Equal("A 班", s.Name);
        Assert.Equal("#112233", s.Color);
        Assert.Equal(new TimeOnly(12, 0), s.Break1Start);
        Assert.Equal(40, s.MonthlyOtCap);
        Assert.NotSame(ShiftCopy.FromShift(s), i);
    }
}
