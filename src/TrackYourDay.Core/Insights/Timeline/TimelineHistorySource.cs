using TrackYourDay.Core.ApplicationTrackers.Breaks;
using TrackYourDay.Core.ApplicationTrackers.GitLab;
using TrackYourDay.Core.ApplicationTrackers.Jira;
using TrackYourDay.Core.ApplicationTrackers.MsTeams;
using TrackYourDay.Core.ApplicationTrackers.UserTasks;
using TrackYourDay.Core.ApplicationTrackers.Shared;
using TrackYourDay.Core.Persistence;
using TrackYourDay.Core.Persistence.Specifications;
using TrackYourDay.Core.SystemTrackers;

namespace TrackYourDay.Core.Insights.Timeline;

public sealed class TimelineHistorySource : ITimelineSource
{
    private readonly Func<DateTime, DateTime, CancellationToken, Task<IReadOnlyList<TimelineOccurrence>>> _load;
    public string Name { get; }

    private TimelineHistorySource(string name, Func<DateTime, DateTime, CancellationToken, Task<IReadOnlyList<TimelineOccurrence>>> load)
    {
        Name = name;
        _load = load;
    }

    public Task<IReadOnlyList<TimelineOccurrence>> LoadAsync(DateTime start, DateTime end, CancellationToken cancellationToken) =>
        _load(start, end, cancellationToken);

    public static IReadOnlyList<ITimelineSource> Create(
        IHistoricalDataRepository<EndedActivity> activities,
        IHistoricalDataRepository<EndedMeeting> meetings,
        IHistoricalDataRepository<EndedBreak> breaks,
        IHistoricalDataRepository<JiraActivity> jira,
        IHistoricalDataRepository<GitLabActivity> gitlab,
        UserTaskService tasks,
        ActivityTracker? activityTracker = null) =>
    [
        IntervalRepository("System activities", activities, "StartDate", "EndDate", a => a.StartDate, a => a.EndDate,
            a => new($"system:{a.Guid}", "System activities", "System activity", a.GetDescription(), a.StartDate, a.EndDate, [])),
        IntervalRepository("Meetings", meetings, "StartDate", "EndDate", m => m.StartDate, m => m.EndDate,
            m => new($"meeting:{m.Guid}", "Meetings", "Meeting", m.GetDescription(), m.StartDate, m.EndDate, [])),
        IntervalRepository("Breaks", breaks, "BreakStartedAt", "BreakEndedAt", b => b.BreakStartedAt, b => b.BreakEndedAt,
            b => b.RevokedAt is null ? new($"break:{b.Guid}", "Breaks", "Break", b.BreakDescription, b.BreakStartedAt, b.BreakEndedAt, []) : null,
            b => b.RevokedAt is null),
        PointRepository("Jira", jira, j => new($"jira:{j.Guid}", "Jira", "Jira event", j.Description, j.OccurrenceDate, null, [])),
        PointRepository("GitLab", gitlab, g => new($"gitlab:{g.Guid}", "GitLab",
            g.UpstreamId.StartsWith("gitlab-commit-", StringComparison.Ordinal) ? "GitLab commit" : "GitLab event",
            g.Description, g.OccurrenceDate, null, [], [g.UpstreamId])),
        new TimelineHistorySource("Tasks", (start, end, _) => Task.FromResult<IReadOnlyList<TimelineOccurrence>>(
            tasks.GetAllTasks().Where(t => t.IsCompleted)
                .Select(t => new TimelineOccurrence($"task:{t.Guid}", "Tasks", "Task", t.GetDescription(), t.StartDate, t.EndDate, []))
                .Where(t => t.Intersects(start, end)).ToArray())),
        new TimelineHistorySource("Raw system events", (start, end, _) =>
        {
            IReadOnlyList<TimelineOccurrence> events = activityTracker?.GetInstantActivities()
                .Where(activity => activity.OccuranceDate >= start && activity.OccuranceDate < end)
                .Select(activity => new TimelineOccurrence(
                    $"system-event:{activity.Guid}", "Raw system events", "Raw system event",
                    activity.SystemState.ActivityDescription, activity.OccuranceDate, null, []))
                .ToArray() ?? [];
            return Task.FromResult(events);
        })
    ];

    private static ITimelineSource IntervalRepository<T>(
        string name,
        IHistoricalDataRepository<T> repository,
        string startProperty,
        string endProperty,
        Func<T, DateTime> getStart,
        Func<T, DateTime> getEnd,
        Func<T, TimelineOccurrence?> map,
        Func<T, bool>? additionalFilter = null) where T : class =>
        new TimelineHistorySource(name, async (start, end, token) =>
        {
            var specification = new TimelineIntervalSpecification<T>(startProperty, endProperty, getStart, getEnd, start, end);
            var items = await repository.FindAsync(specification, token);
            return items.Where(item => additionalFilter is null || additionalFilter(item))
                .Select(map).Where(o => o is not null)
                .Select(o => o!)
                .Where(o => o.Intersects(start, end) || (o.End < o.Start && o.Start >= start && o.Start < end))
                .ToArray();
        });

    private static ITimelineSource PointRepository<T>(
        string name,
        IHistoricalDataRepository<T> repository,
        Func<T, TimelineOccurrence> map) where T : class, IHasOccurrenceDate =>
        new TimelineHistorySource(name, async (start, end, token) =>
        {
            var from = DateOnly.FromDateTime(start);
            var through = DateOnly.FromDateTime(end.AddTicks(-1));
            var items = await repository.FindAsync(new DateRangeSpecification<T>(from, through), token);
            return items.Select(map).Where(o => o.Intersects(start, end)).ToArray();
        });
}
