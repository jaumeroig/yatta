namespace Yatta.Tests.Services;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Yatta.Core.Models;
using Yatta.Data;
using Yatta.Data.Repositories;

/// <summary>Verifies the visible-hour defaults on upgrade and persistence of custom hours.</summary>
public class ScheduleSettingsTests
{
    /// <summary>Existing settings get the default range and can save midnight as the start hour.</summary>
    [Fact]
    public async Task VisibleHours_UpgradeAndRoundTripAsync()
    {
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();
        DbContextOptions<YattaDbContext> options = new DbContextOptionsBuilder<YattaDbContext>()
            .UseSqlite(connection).Options;

        await using (YattaDbContext context = new(options))
        {
            await context.Database.MigrateAsync("20260511092354_AddJiraCodeToActivity");
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO AppSettings (Id, Theme, Notifications, WorkdayTotalTime, MinimizeToTray,
                    NotificationIntervalMinutes, StartWithWindows)
                VALUES (1, 'Dark', 0, '08:00:00', 0, 30, 0)
                """);
            await context.Database.MigrateAsync();

            SettingsRepository repository = new(context);
            AppSettings settings = await repository.GetAsync();
            Assert.Equal((7, 19), (settings.ScheduleStartHour, settings.ScheduleEndHour));
            settings.ScheduleStartHour = 0;
            settings.ScheduleEndHour = 24;
            await repository.UpdateAsync(settings);
        }

        await using YattaDbContext reloaded = new(options);
        AppSettings saved = await new SettingsRepository(reloaded).GetAsync();
        Assert.Equal((0, 24), (saved.ScheduleStartHour, saved.ScheduleEndHour));
        Assert.Equal(Theme.Dark, saved.Theme);
    }
}
