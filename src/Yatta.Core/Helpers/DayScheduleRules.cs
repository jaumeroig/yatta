namespace Yatta.Core.Helpers;

using Yatta.Core.Models;

/// <summary>Calculates local schedule gaps and validates time-only schedule adjustments.</summary>
public static class DayScheduleRules
{
    /// <summary>Returns only unrecorded intervals between existing records, merging overlapping coverage.</summary>
    public static List<(TimeOnly Start, TimeOnly End)> GetGaps(IEnumerable<TimeRecord> records, DateTime now)
    {
        List<(TimeOnly Start, TimeOnly End)> gaps = [];
        DateTime? coveredUntil = null;
        foreach (TimeRecord record in records.OrderBy(r => r.StartTime))
        {
            DateTime start = record.Date.ToDateTime(record.StartTime);
            DateTime end = record.EndTime.HasValue ? record.Date.ToDateTime(record.EndTime.Value) : now;
            if (end <= start) { continue; }
            if (coveredUntil.HasValue && start > coveredUntil.Value)
            {
                gaps.Add((TimeOnly.FromDateTime(coveredUntil.Value), record.StartTime));
            }
            if (!coveredUntil.HasValue || end > coveredUntil) { coveredUntil = end; }
        }
        return gaps;
    }

    /// <summary>Builds a move or resize, adjusting at most the immediate completed neighbor.</summary>
    /// <exception cref="ArgumentException">The gesture would produce an invalid range or overlap.</exception>
    public static IReadOnlyList<TimeRangeChange> Propose(IReadOnlyList<TimeRecord> records, Guid id, TimeOnly start, TimeOnly end, DateTime now)
    {
        List<TimeRecord> ordered = records.OrderBy(r => r.StartTime).ThenBy(r => r.Id).ToList();
        int index = ordered.FindIndex(r => r.Id == id);
        if (index < 0) { throw new ArgumentException("Schedule_Conflict"); }
        TimeRecord original = ordered[index];
        if (!original.EndTime.HasValue) { throw new ArgumentException("Schedule_ActiveLocked"); }
        List<TimeRangeChange> changes = [new(id, original.Date, original.StartTime, original.EndTime.Value, start, end)];
        bool startChanged = start != original.StartTime;
        bool endChanged = end != original.EndTime;
        if (startChanged && !endChanged && index > 0)
        {
            TimeRecord neighbor = ordered[index - 1];
            if (!neighbor.EndTime.HasValue) { throw new ArgumentException("Schedule_ActiveLocked"); }
            if (neighbor.EndTime == original.StartTime || start < neighbor.EndTime)
            {
                changes.Add(new(neighbor.Id, neighbor.Date, neighbor.StartTime, neighbor.EndTime.Value, neighbor.StartTime, start));
            }
        }
        if (endChanged && !startChanged && index + 1 < ordered.Count)
        {
            TimeRecord neighbor = ordered[index + 1];
            if (neighbor.StartTime == original.EndTime || end > neighbor.StartTime)
            {
                if (!neighbor.EndTime.HasValue) { throw new ArgumentException("Schedule_ActiveLocked"); }
                changes.Add(new(neighbor.Id, neighbor.Date, neighbor.StartTime, neighbor.EndTime.Value, end, neighbor.EndTime.Value));
            }
        }
        Validate(records, changes, now, true);
        return changes.Where(c => c.Start != c.ExpectedStart || c.End != c.ExpectedEnd).ToArray();
    }

    /// <summary>Validates expected values and checks changed intervals against the final day's records.</summary>
    public static void Validate(IReadOnlyList<TimeRecord> records, IReadOnlyList<TimeRangeChange> changes, DateTime now, bool preventFuture)
    {
        if (changes.Count is < 1 or > 2 || changes.Select(c => c.RecordId).Distinct().Count() != changes.Count || changes.Select(c => c.Date).Distinct().Count() != 1)
        {
            throw new ArgumentException("Schedule_InvalidRange");
        }
        foreach (TimeRangeChange change in changes)
        {
            TimeRecord? original = records.FirstOrDefault(r => r.Id == change.RecordId);
            if (original is null || original.Date != change.Date || original.StartTime != change.ExpectedStart || original.EndTime != change.ExpectedEnd)
            {
                throw new ArgumentException("Schedule_Conflict");
            }
            if (change.End <= change.Start || (preventFuture && change.Date.ToDateTime(change.End) > now))
            {
                throw new ArgumentException("Schedule_InvalidRange");
            }
            foreach (TimeRecord other in records.Where(r => r.Id != change.RecordId))
            {
                TimeRangeChange? replacement = changes.FirstOrDefault(c => c.RecordId == other.Id);
                TimeOnly otherStart = replacement?.Start ?? other.StartTime;
                TimeOnly otherEnd = replacement?.End ?? other.EndTime ?? TimeOnly.MaxValue;
                if (change.Start < otherEnd && change.End > otherStart)
                {
                    throw new ArgumentException("Validation_OverlappingRecord");
                }
            }
        }
    }
}
