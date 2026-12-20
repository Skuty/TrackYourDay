using FluentAssertions;
using TrackYourDay.Core.Insights.Timeline;

namespace TrackYourDay.Tests.Insights;

public class TimelineProjectionTests
{
    private static readonly DateTime Day = new(2026, 12, 20);

    [Fact]
    public void GivenOverlappingAndAdjacentOccurrences_WhenProjecting_ThenOverlapsUseSeparateTracks()
    {
        var first = Interval("a", "Meeting", 10, 0, 11, 0);
        var second = Interval("b", "Meeting", 10, 30, 11, 30);
        var adjacent = Interval("c", "Meeting", 11, 0, 12, 0);
        var source = new[] { first, second, adjacent };
        var groups = new SourceTimelineGrouping().Group(source);

        var rows = TimelineProjection.Create(source, groups, new TimelineFilter()).Single().Rows;

        rows.Should().HaveCount(3);
        rows.Single(r => r.Occurrence.Id == "a").Track.Should().Be(0);
        rows.Single(r => r.Occurrence.Id == "b").Track.Should().Be(1);
        rows.Single(r => r.Occurrence.Id == "c").Track.Should().Be(0);
    }

    [Fact]
    public void GivenMultipleMemberships_WhenFilteringGroupAndCategory_ThenOnlyMatchingMembershipsRemain()
    {
        var x = Interval("x", "Editor", 9, 0, 10, 0);
        var y = Interval("y", "Editor", 10, 0, 11, 0) with { Categories = ["Work"] };
        var z = Interval("z", "Editor", 11, 0, 12, 0);
        var groups = new[]
        {
            new TimelineGroup("a", "Alpha", ["x", "y"]),
            new TimelineGroup("b", "Beta", ["y", "z"])
        };
        var filter = new TimelineFilter
        {
            Groups = new HashSet<string> { "a", "b" },
            Categories = new HashSet<string> { "Work" }
        };

        var lanes = TimelineProjection.Create([x, y, z], groups, filter);

        lanes.Select(l => l.Group.Id).Should().Equal("a", "b");
        lanes.SelectMany(l => l.Rows).Select(r => r.Occurrence.Id).Should().Equal("y", "y");
    }

    [Fact]
    public void GivenGroupOrOccurrenceText_WhenSearching_ThenMatchesAreCaseInsensitiveAndScoped()
    {
        var x = Interval("x", "Review", 9, 0, 10, 0);
        var y = Interval("y", "JIRA issue", 10, 0, 11, 0);
        var z = Interval("z", "Unrelated", 11, 0, 12, 0);
        var groups = new[]
        {
            new TimelineGroup("a", "Jira project", ["x"]),
            new TimelineGroup("b", "Other", ["y", "z"])
        };

        var lanes = TimelineProjection.Create([x, y, z], groups, new TimelineFilter { Text = "jira" });

        lanes.SelectMany(l => l.Rows).Select(r => r.Occurrence.Id).Should().Equal("x", "y");
    }

    [Fact]
    public void GivenMissingMembershipAndCategory_WhenFiltering_ThenUnassignedRecordsRemainAccessible()
    {
        var item = Interval("x", "Unknown", 9, 0, 10, 0);
        var filter = new TimelineFilter
        {
            Groups = new HashSet<string> { TimelineProjection.Ungrouped },
            Categories = new HashSet<string> { TimelineProjection.Uncategorized }
        };

        var lane = TimelineProjection.Create([item], [], filter).Should().ContainSingle().Subject;

        lane.Rows.Should().ContainSingle().Which.Occurrence.Id.Should().Be("x");
    }

    [Fact]
    public void GivenMultipleEventTypesAndCategories_WhenFiltering_ThenValuesWithinEachFilterAreAlternatives()
    {
        var meeting = Interval("meeting", "Planning", 9, 0, 10, 0) with { Type = "Meeting", Categories = ["Work"] };
        var gitLab = Interval("gitlab", "Commit", 10, 0, 10, 0) with { Type = "GitLab commit", Categories = ["Development"] };
        var unknown = Interval("unknown", "Unknown", 11, 0, 12, 0) with { Type = "System activity" };
        var records = new[] { meeting, gitLab, unknown };
        var groups = new RawTimelineGrouping().Group(records);
        var filter = new TimelineFilter
        {
            Types = new HashSet<string> { "Meeting", "GitLab commit", "System activity" },
            Categories = new HashSet<string> { "Work", "Development", TimelineProjection.Uncategorized }
        };

        var rows = TimelineProjection.Create(records, groups, filter).SelectMany(lane => lane.Rows).ToArray();

        rows.Select(row => row.Occurrence.Id).Should().Equal("meeting", "gitlab", "unknown");
    }

    [Fact]
    public void GivenEveryOptionIsUnchecked_WhenProjecting_ThenNoRecordsAreShown()
    {
        var item = Interval("a", "Activity", 9, 0, 10, 0);
        var groups = new SourceTimelineGrouping().Group([item]);
        var filter = new TimelineFilter { RestrictTypes = true, RestrictCategories = true, RestrictGroups = true };

        TimelineProjection.Create([item], groups, filter).Should().BeEmpty();
    }

    [Fact]
    public void GivenPointAndOvernightInterval_WhenCheckingDay_ThenUsesHalfOpenBoundaries()
    {
        var next = Day.AddDays(1);
        var startPoint = new TimelineOccurrence("a", "GitLab", "GitLab commit", "Commit", Day, null, []);
        var nextPoint = startPoint with { Id = "b", Start = next };
        var overnight = new TimelineOccurrence("c", "Meetings", "Meeting", "Meeting", Day.AddMinutes(-30), Day.AddMinutes(30), []);
        var adjacent = overnight with { End = Day };

        startPoint.Intersects(Day, next).Should().BeTrue();
        nextPoint.Intersects(Day, next).Should().BeFalse();
        overnight.Intersects(Day, next).Should().BeTrue();
        adjacent.Intersects(Day, next).Should().BeFalse();
    }

    [Fact]
    public void GivenGroupingProviders_WhenChangingMode_ThenOccurrenceIdentityAndTimesRemainUnchanged()
    {
        var records = new[]
        {
            Interval("a", "Editor", 9, 0, 10, 0),
            Interval("b", "Editor", 9, 30, 10, 30)
        };
        ITimelineGrouping[] providers = [new SourceTimelineGrouping(), new NameTimelineGrouping(), new RawTimelineGrouping()];

        foreach (var provider in providers)
        {
            var result = TimelineProjection.Create(records, provider.Group(records), new TimelineFilter());
            result.SelectMany(l => l.Rows).Select(r => r.Occurrence).Should().BeEquivalentTo(records);
        }
    }

    [Fact]
    public void GivenUnknownOccurrenceInGroup_WhenProjecting_ThenFailureIsExplicit()
    {
        Action act = () => TimelineProjection.Create([], [new TimelineGroup("bad", "Bad", ["missing"])], new TimelineFilter());

        act.Should().Throw<InvalidOperationException>().WithMessage("*missing*");
    }

    private static TimelineOccurrence Interval(string id, string description, int startHour, int startMinute, int endHour, int endMinute) =>
        new(id, "Meetings", "Meeting", description, Day.AddHours(startHour).AddMinutes(startMinute),
            Day.AddHours(endHour).AddMinutes(endMinute), []);
}
