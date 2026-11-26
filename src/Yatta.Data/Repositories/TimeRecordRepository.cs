namespace Yatta.Data.Repositories;

using Microsoft.EntityFrameworkCore;
using Yatta.Core.Helpers;
using Yatta.Core.Interfaces;
using Yatta.Core.Models;

/// <summary>
/// Implementation of the time records repository.
/// </summary>
public class TimeRecordRepository : ITimeRecordRepository
{
    /// <inheritdoc/>
    public async Task ApplyTimeChangesAsync(IReadOnlyList<TimeRangeChange> changes, DateTime now, bool preventFuture = true, CancellationToken cancellationToken = default)
    {
        if (changes.Count is < 1 or > 2) { throw new ArgumentException("Schedule_InvalidRange"); }
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        DateOnly date = changes[0].Date;
        List<TimeRecord> records = await dbContext.TimeRecords.AsNoTracking().Where(r => r.Date == date).ToListAsync(cancellationToken);
        DayScheduleRules.Validate(records, changes, now, preventFuture);
        foreach (TimeRangeChange change in changes)
        {
            int affected = await dbContext.TimeRecords
                .Where(r => r.Id == change.RecordId && r.Date == change.Date && r.StartTime == change.ExpectedStart && r.EndTime == change.ExpectedEnd)
                .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.StartTime, change.Start).SetProperty(r => r.EndTime, (TimeOnly?)change.End), cancellationToken);
            if (affected != 1) { throw new ArgumentException("Schedule_Conflict"); }
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private readonly YattaDbContext dbContext;

    public TimeRecordRepository(YattaDbContext context)
    {
        dbContext = context;
    }

    public async Task<IEnumerable<TimeRecord>> GetAllAsync()
    {
        return await dbContext.TimeRecords
            .AsNoTracking()
            .OrderByDescending(tr => tr.Date)
            .ThenByDescending(tr => tr.StartTime)
            .ToListAsync();
    }

    public async Task<TimeRecord?> GetByIdAsync(Guid id)
    {
        return await dbContext.TimeRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(tr => tr.Id == id);
    }

    public async Task<IEnumerable<TimeRecord>> GetByDateAsync(DateOnly date)
    {
        return await dbContext.TimeRecords
            .AsNoTracking()
            .Where(tr => tr.Date == date)
            .OrderBy(tr => tr.StartTime)
            .ToListAsync();
    }

    public async Task<IEnumerable<TimeRecord>> GetByDateRangeAsync(DateOnly startDate, DateOnly endDate)
    {
        return await dbContext.TimeRecords
            .AsNoTracking()
            .Where(tr => tr.Date >= startDate && tr.Date <= endDate)
            .OrderBy(tr => tr.Date)
            .ThenBy(tr => tr.StartTime)
            .ToListAsync();
    }

    public async Task<IEnumerable<TimeRecord>> GetByActivityIdAsync(Guid activityId)
    {
        return await dbContext.TimeRecords
            .AsNoTracking()
            .Where(tr => tr.ActivityId == activityId)
            .OrderByDescending(tr => tr.Date)
            .ThenByDescending(tr => tr.StartTime)
            .ToListAsync();
    }

    public async Task<TimeRecord?> GetActiveAsync()
    {
        return await dbContext.TimeRecords
            .AsNoTracking()
            .Where(tr => tr.EndTime == null)
            .OrderByDescending(tr => tr.Date)
            .ThenByDescending(tr => tr.StartTime)
            .FirstOrDefaultAsync();
    }

    public async Task<TimeRecord> AddAsync(TimeRecord timeRecord)
    {
        dbContext.TimeRecords.Add(timeRecord);

        await dbContext.SaveChangesAsync();

        return timeRecord;
    }

    public async Task UpdateAsync(TimeRecord timeRecord)
    {
        // Load the existing tracked entity and update its properties to avoid
        // identity conflicts when a different instance with the same key
        // is provided (EF Core throws if two instances with same key are tracked).

        var existing = await GetTrackedByIdAsync(timeRecord.Id) ??
            throw new InvalidOperationException($"TimeRecord with Id '{timeRecord.Id}' not found.");

        existing.ActivityId = timeRecord.ActivityId;
        existing.Date = timeRecord.Date;
        existing.StartTime = timeRecord.StartTime;
        existing.EndTime = timeRecord.EndTime;
        existing.Notes = timeRecord.Notes;
        existing.Link = timeRecord.Link;
        existing.Telework = timeRecord.Telework;

        await dbContext.SaveChangesAsync();
        dbContext.Entry(existing).State = EntityState.Detached;
    }

    public async Task DeleteAsync(Guid id)
    {
        var timeRecord = await GetTrackedByIdAsync(id);

        if (timeRecord is null)
            return;

        dbContext.TimeRecords.Remove(timeRecord);
        await dbContext.SaveChangesAsync();
    }

    /// <inheritdoc/>
    public async Task<TimeRecord?> GetLastRecordAsync()
    {
        return await dbContext.TimeRecords
            .AsNoTracking()
            .Where(tr => tr.EndTime != null)
            .OrderByDescending(tr => tr.Date)
            .ThenByDescending(tr => tr.EndTime)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> HasRecordsBeforeDateAsync(DateOnly date)
    {
        return await dbContext.TimeRecords
            .AnyAsync(tr => tr.Date < date);
    }

    /// <inheritdoc/>
    public async Task<int> CountBeforeDateAsync(DateOnly date)
    {
        return await dbContext.TimeRecords
            .Where(tr => tr.Date < date)
            .CountAsync();
    }

    /// <inheritdoc/>
    public async Task<int> DeleteBeforeDateAsync(DateOnly date)
    {
        return await dbContext.TimeRecords
            .Where(tr => tr.Date < date)
            .ExecuteDeleteAsync();
    }

    private async Task<TimeRecord?> GetTrackedByIdAsync(Guid id)
    {
        return await dbContext.TimeRecords.FindAsync(id);
    }
}
