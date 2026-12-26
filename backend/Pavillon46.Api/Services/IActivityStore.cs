using Pavillon46.Api.Models;

namespace Pavillon46.Api.Services;

public interface IActivityStore
{
    Task RecordEventAsync(ActivityEvent ev, CancellationToken ct = default);
    Task<ActivityReport> GetReportAsync(ActivityReportFilters filters, CancellationToken ct = default);
}

public static class ActivityStoreExtensions
{
    /// <summary>Every page view of whole days in Swiss time, both included.</summary>
    public static Task<ActivityReport> PageViewsAsync(this IActivityStore store, DateOnly first, DateOnly last, CancellationToken ct = default)
    {
        var start = MeetingCalendar.ResolveInstant(first, TimeOnly.MinValue).UtcDateTime.ToString("o");
        var end = MeetingCalendar.ResolveInstant(last, TimeOnly.MaxValue).UtcDateTime.ToString("o");
        return store.GetReportAsync(new ActivityReportFilters
        {
            From = start,
            To = end,
            Days = $"PartitionKey ge '{start[..10]}' and PartitionKey le '{end[..10]}'",
            Type = "page_view",
            Limit = int.MaxValue,
        }, ct);
    }
}
