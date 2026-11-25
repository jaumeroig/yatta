namespace Yatta.Core.Helpers;

using System.Globalization;
using Yatta.Core.Models;

/// <summary>Orders and searches activity choices consistently.</summary>
public static class ActivitySearch
{
    /// <summary>Returns matching activities, placing up to five recent choices first for an empty query.</summary>
    public static List<Activity> Find(IEnumerable<Activity> activities, IEnumerable<TimeRecord> records, string query)
    {
        List<Activity> options = activities.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (!string.IsNullOrWhiteSpace(query))
        {
            CompareInfo comparer = CultureInfo.CurrentCulture.CompareInfo;
            return options.Where(a => comparer.IndexOf(a.Name, query.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0 ||
                comparer.IndexOf(a.JiraCode ?? string.Empty, query.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0).ToList();
        }
        List<Guid> recent = records.OrderByDescending(r => r.Date).ThenByDescending(r => r.StartTime)
            .Select(r => r.ActivityId).Distinct().Where(id => options.Any(a => a.Id == id)).Take(5).ToList();
        return recent.Select(id => options.First(a => a.Id == id)).Concat(options.Where(a => !recent.Contains(a.Id))).ToList();
    }
}
