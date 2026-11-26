namespace Yatta.Tests.Services;

using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Yatta.Core.Models;
using Yatta.Data;
using Yatta.Data.Repositories;

/// <summary>Tests atomic time-only schedule updates against real SQLite transactions.</summary>
public class ScheduleRepositoryTests
{
    /// <summary>Both boundaries and undo commit together while metadata remains intact.</summary>
    [Fact]
    public async Task ApplyTimeChanges_PreservesMetadataAndSupportsUndo()
    {
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();
        await using YattaDbContext context = new(new DbContextOptionsBuilder<YattaDbContext>().UseSqlite(connection).Options);
        TimeRecord[] records = await SeedAsync(context);
        TimeRecordRepository repository = new(context);
        TimeRangeChange[] changes = Changes(records);
        await repository.ApplyTimeChangesAsync(changes, DateTime.Now);
        List<TimeRecord> saved = await context.TimeRecords.AsNoTracking().OrderBy(r => r.StartTime).ToListAsync();
        Assert.Equal(new TimeOnly(9, 30), saved[0].EndTime);
        Assert.Equal(new TimeOnly(9, 30), saved[1].StartTime);
        Assert.All(saved, record => { Assert.Equal("Notes", record.Notes); Assert.Equal("https://example.com", record.Link); Assert.True(record.Telework); });
        await repository.ApplyTimeChangesAsync(changes.Select(c => c.Reverse()).ToArray(), DateTime.Now, false);
        Assert.Equal(new TimeOnly(10, 0), (await context.TimeRecords.AsNoTracking().SingleAsync(r => r.Id == records[0].Id)).EndTime);
    }

    /// <summary>A stale second record prevents either time update.</summary>
    [Fact]
    public async Task ApplyTimeChanges_RejectsStaleNeighbor()
    {
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();
        await using YattaDbContext context = new(new DbContextOptionsBuilder<YattaDbContext>().UseSqlite(connection).Options);
        TimeRecord[] records = await SeedAsync(context);
        TimeRangeChange[] changes = Changes(records);
        await context.TimeRecords.Where(r => r.Id == records[1].Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.StartTime, new TimeOnly(10, 5)));
        await Assert.ThrowsAsync<ArgumentException>(() => new TimeRecordRepository(context).ApplyTimeChangesAsync(changes, DateTime.Now));
        Assert.Equal(new TimeOnly(10, 0), (await context.TimeRecords.AsNoTracking().SingleAsync(r => r.Id == records[0].Id)).EndTime);
    }

    /// <summary>A database error after the first SQL update rolls the entire gesture back.</summary>
    [Fact]
    public async Task ApplyTimeChanges_RollsBackWhenSecondWriteFails()
    {
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();
        FailSecondUpdate interceptor = new();
        await using YattaDbContext context = new(new DbContextOptionsBuilder<YattaDbContext>().UseSqlite(connection).AddInterceptors(interceptor).Options);
        TimeRecord[] records = await SeedAsync(context);
        interceptor.Enabled = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new TimeRecordRepository(context).ApplyTimeChangesAsync(Changes(records), DateTime.Now));
        Assert.Equal(new TimeOnly(10, 0), (await context.TimeRecords.AsNoTracking().SingleAsync(r => r.Id == records[0].Id)).EndTime);
        Assert.Equal(new TimeOnly(10, 0), (await context.TimeRecords.AsNoTracking().SingleAsync(r => r.Id == records[1].Id)).StartTime);
    }

    private static TimeRangeChange[] Changes(TimeRecord[] records) =>
    [
        new(records[0].Id, records[0].Date, records[0].StartTime, records[0].EndTime!.Value, records[0].StartTime, new TimeOnly(9, 30)),
        new(records[1].Id, records[1].Date, records[1].StartTime, records[1].EndTime!.Value, new TimeOnly(9, 30), records[1].EndTime!.Value)
    ];

    private static async Task<TimeRecord[]> SeedAsync(YattaDbContext context)
    {
        await context.Database.EnsureCreatedAsync();
        Activity activity = new() { Id = Guid.NewGuid(), Name = "Work", Color = "#008a50" };
        context.Activities.Add(activity);
        TimeRecord[] records = Enumerable.Range(0, 2).Select(i => new TimeRecord
        {
            Id = Guid.NewGuid(), Date = new DateOnly(2026, 1, 15), ActivityId = activity.Id,
            StartTime = new TimeOnly(9 + i, 0), EndTime = new TimeOnly(10 + i, 0),
            Notes = "Notes", Link = "https://example.com", Telework = true
        }).ToArray();
        context.TimeRecords.AddRange(records);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return records;
    }

    private sealed class FailSecondUpdate : DbCommandInterceptor
    {
        public bool Enabled { get; set; }
        private int _updates;
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase) && ++_updates == 2)
            {
                throw new InvalidOperationException("Simulated second-write failure.");
            }
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
