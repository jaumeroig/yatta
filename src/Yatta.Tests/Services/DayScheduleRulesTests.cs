namespace Yatta.Tests.Services;

using Yatta.Core.Helpers;
using Yatta.Core.Models;

/// <summary>Protects gap calculation, neighboring boundaries, and schedule validation.</summary>
public class DayScheduleRulesTests
{
    private static readonly DateOnly Date = new(2026, 1, 15);
    private static readonly DateTime Now = Date.ToDateTime(new TimeOnly(18, 0));

    private static TimeRecord Record(int start, int? end) => new()
    {
        Id = Guid.NewGuid(), Date = Date, ActivityId = Guid.NewGuid(),
        StartTime = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(start)),
        EndTime = end.HasValue ? TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(end.Value)) : null
    };

    /// <summary>Only internal uncovered intervals count as gaps; overlap coverage is merged.</summary>
    [Fact]
    public void Gaps_ExcludeLeadingTrailingAndOverlappingCoverage()
    {
        TimeRecord a = Record(480, 600);
        TimeRecord b = Record(540, 570);
        TimeRecord c = Record(660, 720);
        Assert.Equal(new[] { (new TimeOnly(10, 0), new TimeOnly(11, 0)) }, DayScheduleRules.GetGaps([c, b, a], Now));
        Assert.Empty(DayScheduleRules.GetGaps([], Now));
        Assert.Empty(DayScheduleRules.GetGaps([a], Now));
    }

    /// <summary>A running record covers through the current local time.</summary>
    [Fact]
    public void Gaps_HandleActiveAndContiguousRecords()
    {
        Assert.Empty(DayScheduleRules.GetGaps([Record(480, 540), Record(540, null)], Now));
        Assert.Single(DayScheduleRules.GetGaps([Record(480, 540), Record(600, null)], Now));
    }

    /// <summary>A shared end boundary follows in either direction without mutating the inputs.</summary>
    [Theory]
    [InlineData(570)]
    [InlineData(630)]
    public void Resize_SharedBoundaryMovesNeighbor(int end)
    {
        TimeRecord a = Record(480, 600);
        TimeRecord b = Record(600, 720);
        IReadOnlyList<TimeRangeChange> changes = DayScheduleRules.Propose([a, b], a.Id, a.StartTime, TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(end)), Now);
        Assert.Equal(2, changes.Count);
        Assert.Equal(changes[0].End, changes[1].Start);
        Assert.Equal(new TimeOnly(10, 0), a.EndTime);
        Assert.Equal(new TimeOnly(10, 0), b.StartTime);
    }

    /// <summary>A start resize updates the preceding shared boundary.</summary>
    [Fact]
    public void Resize_StartUpdatesPreviousEnd()
    {
        TimeRecord a = Record(480, 600);
        TimeRecord b = Record(600, 720);
        IReadOnlyList<TimeRangeChange> changes = DayScheduleRules.Propose([a, b], b.Id, new TimeOnly(9, 30), b.EndTime!.Value, Now);
        Assert.Equal(2, changes.Count);
        Assert.Equal(new TimeOnly(9, 30), changes[1].End);
    }

    /// <summary>Expansion consumes a gap before touching its neighbor; shrinking preserves gaps.</summary>
    [Theory]
    [InlineData(570, 1)]
    [InlineData(630, 1)]
    [InlineData(690, 2)]
    public void Resize_GapIsConsumedBeforeNeighbor(int end, int count)
    {
        TimeRecord a = Record(480, 600);
        TimeRecord b = Record(660, 720);
        Assert.Equal(count, DayScheduleRules.Propose([a, b], a.Id, a.StartTime, TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(end)), Now).Count);
    }

    /// <summary>A move rejects overlap rather than shifting a neighbor, and permits a free interval.</summary>
    [Fact]
    public void Move_RejectsCollisionAndPreservesDuration()
    {
        TimeRecord a = Record(480, 540);
        TimeRecord b = Record(600, 660);
        Assert.Throws<ArgumentException>(() => DayScheduleRules.Propose([a, b], a.Id, new TimeOnly(9, 30), new TimeOnly(10, 30), Now));
        TimeRangeChange change = Assert.Single(DayScheduleRules.Propose([a, b], a.Id, new TimeOnly(11, 0), new TimeOnly(12, 0), Now));
        Assert.Equal(a.EndTime - a.StartTime, change.End - change.Start);
    }

    /// <summary>Adjustments cannot delete neighbors, cascade through another record, or touch active records.</summary>
    [Fact]
    public void Resize_RejectsErasedNeighborAndActiveNeighbor()
    {
        TimeRecord a = Record(480, 600);
        TimeRecord b = Record(600, 660);
        TimeRecord c = Record(660, 720);
        Assert.Throws<ArgumentException>(() => DayScheduleRules.Propose([a, b, c], a.Id, a.StartTime, new TimeOnly(11, 30), Now));
        b.EndTime = null;
        Assert.Throws<ArgumentException>(() => DayScheduleRules.Propose([a, b], a.Id, a.StartTime, new TimeOnly(10, 30), Now));
        Assert.Throws<ArgumentException>(() => DayScheduleRules.Propose([b], b.Id, new TimeOnly(10, 30), new TimeOnly(11, 0), Now));
    }

    /// <summary>Invalid or future ranges are rejected before persistence.</summary>
    [Theory]
    [InlineData(600, 600)]
    [InlineData(650, 600)]
    [InlineData(600, 1200)]
    public void Resize_RejectsInvalidAndFutureTimes(int start, int end)
    {
        TimeRecord record = Record(600, 660);
        Assert.Throws<ArgumentException>(() => DayScheduleRules.Propose([record], record.Id, TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(start)), TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(end)), Now));
    }

    /// <summary>Undo exchanges expected and proposed times and is rejected after another change.</summary>
    [Fact]
    public void Undo_IsGuardedByCommittedTimes()
    {
        TimeRecord record = Record(480, 540);
        TimeRangeChange change = Assert.Single(DayScheduleRules.Propose([record], record.Id, new TimeOnly(9, 0), new TimeOnly(10, 0), Now));
        Assert.Equal(change, change.Reverse().Reverse());
        Assert.Throws<ArgumentException>(() => DayScheduleRules.Validate([record], [change.Reverse()], Now, false));
        record.StartTime = change.Start;
        record.EndTime = change.End;
        DayScheduleRules.Validate([record], [change.Reverse()], Now, false);
    }
}
