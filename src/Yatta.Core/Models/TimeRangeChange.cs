namespace Yatta.Core.Models;

/// <summary>Describes an optimistic, time-only update to a completed record.</summary>
/// <param name="RecordId">The record identifier.</param>
/// <param name="Date">The unchanged local date.</param>
/// <param name="ExpectedStart">The original start time.</param>
/// <param name="ExpectedEnd">The original end time.</param>
/// <param name="Start">The proposed start time.</param>
/// <param name="End">The proposed end time.</param>
public sealed record TimeRangeChange(Guid RecordId, DateOnly Date, TimeOnly ExpectedStart, TimeOnly ExpectedEnd, TimeOnly Start, TimeOnly End)
{
    /// <summary>Returns the inverse update, guarded by the committed times.</summary>
    public TimeRangeChange Reverse() => new(RecordId, Date, Start, End, ExpectedStart, ExpectedEnd);
}
