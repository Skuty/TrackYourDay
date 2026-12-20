using FluentAssertions;
using Moq;
using TrackYourDay.Core.ApplicationTrackers.Breaks;
using TrackYourDay.Core.ApplicationTrackers.GitLab;
using TrackYourDay.Core.ApplicationTrackers.Jira;
using TrackYourDay.Core.ApplicationTrackers.MsTeams;
using TrackYourDay.Core.ApplicationTrackers.UserTasks;
using TrackYourDay.Core.Insights.Timeline;
using TrackYourDay.Core.Persistence;
using TrackYourDay.Core.Persistence.Specifications;
using TrackYourDay.Core.SystemTrackers;

namespace TrackYourDay.Tests.Insights;

public class TimelineHistorySourceTests
{
    [Fact]
    public async Task GivenGitLabRecords_WhenLoading_ThenOnlyCommitIdentifiersAreClassifiedAsCommits()
    {
        var date = new DateTime(2026, 12, 20);
        var gitlab = Repository(new[]
        {
            new GitLabActivity { UpstreamId = "gitlab-commit-4-abc", OccurrenceDate = date.AddHours(9), Description = "Change" },
            new GitLabActivity { UpstreamId = "gitlab-comment-5", OccurrenceDate = date.AddHours(10), Description = "Comment on commit" },
            new GitLabActivity { UpstreamId = "gitlab-commit-4-other", OccurrenceDate = date.AddDays(1), Description = "Tomorrow" }
        });
        var sources = Sources(gitlab: gitlab);

        var result = await sources.Single(s => s.Name == "GitLab").LoadAsync(date, date.AddDays(1), default);

        result.Should().HaveCount(2);
        result.Should().ContainSingle(o => o.Type == "GitLab commit" && o.IsPoint && o.Start == date.AddHours(9));
        result.Should().ContainSingle(o => o.Type == "GitLab event" && o.IsPoint && o.Start == date.AddHours(10));
    }

    [Fact]
    public async Task GivenOvernightAndRevokedBreaks_WhenLoading_ThenOnlyNonRevokedOverlappingBreakAppears()
    {
        var date = new DateTime(2026, 12, 20);
        var included = new EndedBreak(Guid.NewGuid(), date.AddMinutes(-30), date.AddMinutes(30), "Overnight");
        var revoked = new EndedBreak(Guid.NewGuid(), date.AddHours(10), date.AddHours(11), "Revoked")
            .MarkAsRevoked(date.AddHours(12));
        var breaks = Repository(new[] { included, revoked });

        var result = await Sources(breaks: breaks).Single(s => s.Name == "Breaks")
            .LoadAsync(date, date.AddDays(1), default);

        result.Should().ContainSingle().Which.Should().Match<TimelineOccurrence>(
            o => o.Id == $"break:{included.Guid}" && o.Start == included.BreakStartedAt && o.End == included.BreakEndedAt);
    }

    private static IReadOnlyList<ITimelineSource> Sources(
        IHistoricalDataRepository<GitLabActivity>? gitlab = null,
        IHistoricalDataRepository<EndedBreak>? breaks = null) =>
        TimelineHistorySource.Create(
            Repository(Array.Empty<EndedActivity>()),
            Repository(Array.Empty<EndedMeeting>()),
            breaks ?? Repository(Array.Empty<EndedBreak>()),
            Repository(Array.Empty<JiraActivity>()),
            gitlab ?? Repository(Array.Empty<GitLabActivity>()),
            new UserTaskService());

    private static IHistoricalDataRepository<T> Repository<T>(T[] data) where T : class
    {
        var repository = new Mock<IHistoricalDataRepository<T>>();
        repository.Setup(r => r.FindAsync(It.IsAny<ISpecification<T>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(data);
        return repository.Object;
    }
}
