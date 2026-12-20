namespace TrackYourDay.Core.Insights.Timeline;

public static class TimelineProjection
{
    public const string Uncategorized = "Uncategorized";
    public const string Ungrouped = "ungrouped";

    public static IReadOnlyList<TimelineLane> Create(
        IReadOnlyList<TimelineOccurrence> occurrences,
        IReadOnlyList<TimelineGroup> groups,
        TimelineFilter filter)
    {
        var byId = occurrences.ToDictionary(o => o.Id, StringComparer.Ordinal);
        var assigned = groups.SelectMany(g => g.OccurrenceIds).ToHashSet(StringComparer.Ordinal);
        var missing = occurrences.Where(o => !assigned.Contains(o.Id)).Select(o => o.Id).ToArray();
        var allGroups = missing.Length == 0
            ? groups
            : groups.Append(new TimelineGroup(Ungrouped, "Ungrouped", missing)).ToArray();
        var result = new List<TimelineLane>();

        foreach (var group in allGroups)
        {
            if ((filter.RestrictGroups || filter.Groups.Count > 0) && !filter.Groups.Contains(group.Id))
                continue;

            var groupMatches = !string.IsNullOrWhiteSpace(filter.Text) &&
                group.Label.Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase);
            var items = group.OccurrenceIds.Distinct(StringComparer.Ordinal)
                .Select(id => byId.TryGetValue(id, out var item)
                    ? item
                    : throw new InvalidOperationException($"Group '{group.Label}' references unknown occurrence '{id}'."))
                .Where(o => (!filter.RestrictTypes && filter.Types.Count == 0) || filter.Types.Contains(o.Type))
                .Where(o => (!filter.RestrictCategories && filter.Categories.Count == 0) ||
                    (o.Categories.Count == 0 && filter.Categories.Contains(Uncategorized)) ||
                    o.Categories.Any(filter.Categories.Contains))
                .Where(o => string.IsNullOrWhiteSpace(filter.Text) || groupMatches ||
                    o.Description.Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    o.Source.Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    o.Type.Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    (o.SearchableMetadata?.Any(value => value.Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase)) ?? false))
                .OrderBy(o => o.Start).ThenBy(o => o.End ?? o.Start).ThenBy(o => o.Id, StringComparer.Ordinal)
                .ToArray();
            if (items.Length == 0)
                continue;

            var ends = new List<DateTime>();
            var rows = new List<TimelineRow>();
            foreach (var item in items)
            {
                var track = ends.FindIndex(end => end <= item.Start);
                var effectiveEnd = item.IsPoint ? item.Start.AddTicks(1) : item.End!.Value;
                if (track < 0)
                {
                    track = ends.Count;
                    ends.Add(effectiveEnd);
                }
                else
                    ends[track] = effectiveEnd;
                rows.Add(new TimelineRow(item, track));
            }
            result.Add(new TimelineLane(group, rows));
        }
        return result;
    }
}

public sealed class SourceTimelineGrouping : ITimelineGrouping
{
    public string Id => "source";
    public string Name => "By source";
    public IReadOnlyList<TimelineGroup> Group(IReadOnlyList<TimelineOccurrence> occurrences) =>
        occurrences.GroupBy(o => o.Source, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new TimelineGroup("source:" + g.Key, g.Key, g.Select(o => o.Id).ToArray())).ToArray();
}

public sealed class NameTimelineGrouping : ITimelineGrouping
{
    public string Id => "name";
    public string Name => "By name";
    public IReadOnlyList<TimelineGroup> Group(IReadOnlyList<TimelineOccurrence> occurrences) =>
        occurrences.GroupBy(o => o.Description, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new TimelineGroup("name:" + g.Key, g.Key, g.Select(o => o.Id).ToArray())).ToArray();
}

public sealed class RawTimelineGrouping : ITimelineGrouping
{
    public string Id => "raw";
    public string Name => "Ungrouped / raw records";
    public IReadOnlyList<TimelineGroup> Group(IReadOnlyList<TimelineOccurrence> occurrences) =>
        [new TimelineGroup("raw", "All records", occurrences.Select(o => o.Id).ToArray())];
}
