namespace Yatta.Tests.Services;

using Moq;
using Yatta.Core.Interfaces;
using Yatta.Core.Models;
using Yatta.Core.Services;

/// <summary>Verifies complete calendar ranges and effective configuration overrides.</summary>
public class CalendarSummaryTests
{
    [Theory]
    [InlineData(2024, 2, 29)]
    [InlineData(2026, 2, 28)]
    [InlineData(2026, 12, 31)]
    [InlineData(2026, 4, 30)]
    public async Task Month_IncludesEmptyDaysAndUsesOverrides(int year, int month, int count)
    {
        DateOnly first = new(year, month, 1);
        DateOnly last = first.AddMonths(1).AddDays(-1);
        Mock<IWorkdayRepository> workdays = new();
        Mock<ISettingsRepository> settings = new();
        settings.Setup(r => r.GetAsync()).ReturnsAsync(new AppSettings { DefaultWorkingDaysMask = 31, WorkdayTotalTime = TimeSpan.FromHours(8) });
        workdays.Setup(r => r.GetByDateRangeAsync(first, last)).ReturnsAsync(new[] { new Workday { Date = first, DayType = DayType.Holiday, TargetDuration = TimeSpan.FromHours(8) }, new Workday { Date = first.AddDays(1), DayType = DayType.IntensiveDay, TargetDuration = TimeSpan.FromHours(6) } });
        WorkdayConfigService config = new(workdays.Object, settings.Object);
        Mock<ITimeRecordRepository> records = new();
        records.Setup(r => r.GetByDateRangeAsync(first, last)).ReturnsAsync(Array.Empty<TimeRecord>());
        Mock<IActivityRepository> activities = new();
        activities.Setup(r => r.GetAllAsync()).ReturnsAsync(Array.Empty<Activity>());
        DashboardService dashboard = new(records.Object, activities.Object, config, new TimeCalculatorService());
        PeriodReport report = await dashboard.GetMonthReportAsync(year, month);
        Assert.Equal(count, report.DailyBreakdown.Count);
        Assert.Equal(first, report.DailyBreakdown[0].Date);
        Assert.Equal(last, report.DailyBreakdown[^1].Date);
        Assert.Equal(DayType.Holiday, report.DailyBreakdown[0].DayType);
        Assert.Equal(TimeSpan.Zero, report.DailyBreakdown[0].TargetDuration);
        Assert.Equal(TimeSpan.FromHours(6), report.DailyBreakdown[1].TargetDuration);
        Assert.All(report.DailyBreakdown, day => Assert.Equal(0, day.TotalHours));
        workdays.Verify(r => r.GetByDateRangeAsync(first, last), Times.Once);
        settings.Verify(r => r.GetAsync(), Times.Once);
        Assert.Equal(1, report.DayTypeCounts[DayType.Holiday]);
        Assert.Equal(report.TotalTarget, TimeSpan.FromTicks(report.DailyBreakdown.Sum(d => d.TargetDuration.Ticks)));
    }

    [Fact]
    public async Task Range_RejectsReversedDates()
    {
        WorkdayConfigService service = new(Mock.Of<IWorkdayRepository>(), Mock.Of<ISettingsRepository>());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetEffectiveConfigurationsAsync(new DateOnly(2026, 2, 2), new DateOnly(2026, 2, 1)));
    }
}
