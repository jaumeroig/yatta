namespace Yatta.Tests.Services;

using Yatta.Core.Helpers;
using Yatta.Core.Models;

/// <summary>Verifies activity matching and recent ordering.</summary>
public class ActivitySearchTests
{
    [Theory]
    [InlineData("reunion")]
    [InlineData("REUNIÓN")]
    [InlineData("yat-42")]
    public void Find_MatchesNameAndJiraIgnoringCaseAndAccents(string query)
    {
        Activity activity = new() { Id = Guid.NewGuid(), Name = "Reunión", JiraCode = "YAT-42" };
        Assert.Equal(activity, Assert.Single(ActivitySearch.Find([activity], [], query)));
        Assert.Empty(ActivitySearch.Find([activity], [], "missing"));
    }

    [Fact]
    public void Find_PutsFiveDistinctEligibleRecentActivitiesBeforeAlphabeticalRemainder()
    {
        List<Activity> activities = Enumerable.Range(0, 7).Select(i => new Activity { Id = Guid.NewGuid(), Name = i.ToString() }).ToList();
        DateOnly date = new(2026, 11, 11);
        List<TimeRecord> records = activities.Select((a, i) => new TimeRecord { ActivityId = a.Id, Date = date, StartTime = new TimeOnly(i, 0) }).ToList();
        records.Add(new TimeRecord { ActivityId = activities[6].Id, Date = date, StartTime = new TimeOnly(8, 0) });
        records.Add(new TimeRecord { ActivityId = Guid.NewGuid(), Date = date.AddDays(1) });
        Assert.Equal(new[] { "6", "5", "4", "3", "2", "0", "1" }, ActivitySearch.Find(activities, records, string.Empty).Select(a => a.Name));
        Assert.Equal(7, ActivitySearch.Find(activities, records, string.Empty).Select(a => a.Id).Distinct().Count());
    }
}
