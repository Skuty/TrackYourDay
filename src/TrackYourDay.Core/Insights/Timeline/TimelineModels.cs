namespace TrackYourDay.Core.Insights.Timeline;

public sealed record TimelineOccurrence(
    string Id,
    string Source,
    string Type,
    string Description,
    DateTime Start,
    DateTime? End,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string>? SearchableMetadata = null)
{
    public bool IsPoint => End is null || End == Start;

    public bool Intersects(DateTime start, DateTime end) =>
        IsPoint ? Start >= start && Start < end : Start < end && End > start;
}

public sealed record TimelineGroup(
    string Id, string Label, IReadOnlyList<string> OccurrenceIds,
    DateTime? Start = null, DateTime? End = null);

public sealed record TimelineRow(TimelineOccurrence Occurrence, int Track);

public sealed record TimelineLane(TimelineGroup Group, IReadOnlyList<TimelineRow> Rows);

public interface ITimelineSource
{
    string Name { get; }
    Task<IReadOnlyList<TimelineOccurrence>> LoadAsync(DateTime start, DateTime end, CancellationToken cancellationToken);
}

public interface ITimelineGrouping
{
    string Id { get; }
    string Name { get; }
    IReadOnlyList<TimelineGroup> Group(IReadOnlyList<TimelineOccurrence> occurrences);
}

public sealed class TimelineFilter
{
    public string Text { get; init; } = "";
    public IReadOnlySet<string> Types { get; init; } = new HashSet<string>();
    public bool RestrictTypes { get; init; }
    public IReadOnlySet<string> Categories { get; init; } = new HashSet<string>();
    public bool RestrictCategories { get; init; }
    public IReadOnlySet<string> Groups { get; init; } = new HashSet<string>();
    public bool RestrictGroups { get; init; }
}
