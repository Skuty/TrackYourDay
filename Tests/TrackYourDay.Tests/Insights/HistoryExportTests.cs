using System.IO.Compression;
using System.Text;
using FluentAssertions;
using TrackYourDay.Core.ApplicationTrackers.Breaks;
using TrackYourDay.Core.ApplicationTrackers.GitLab;
using TrackYourDay.Core.ApplicationTrackers.Jira;
using TrackYourDay.Core.ApplicationTrackers.MsTeams;
using TrackYourDay.Core.ApplicationTrackers.UserTasks;
using TrackYourDay.Core.Insights.Analytics;
using TrackYourDay.Core.SystemTrackers;
using TrackYourDay.Core.SystemTrackers.SystemStates;
using Xunit;

namespace TrackYourDay.Tests.Insights;

public class HistoryExportTests
{
    [Fact]
    public void GivenOverlappingActivitiesAndBreaks_WhenExporting_ThenSummaryAvoidsDoubleCountingAndSplitsDays()
    {
        var start = new DateTime(2026, 1, 1, 23, 0, 0);
        var activities = new[]
        {
            new EndedActivity(start, start.AddHours(2), SystemStateFactory.ApplicationStartedEvent("Track Your Day")),
            new EndedActivity(start.AddMinutes(30), start.AddHours(1), SystemStateFactory.FocusOnApplicationState("Editor"))
        };
        var breaks = new[]
        {
            new EndedBreak(Guid.NewGuid(), start.AddMinutes(30), start.AddMinutes(90), "Break"),
            new EndedBreak(Guid.NewGuid(), start.AddMinutes(45), start.AddMinutes(75), "Overlap"),
            new EndedBreak(Guid.NewGuid(), start, start.AddHours(1), "Revoked").MarkAsRevoked(start.AddHours(2))
        };

        using var zip = Open(HistoryExport.Create(activities, breaks, [], [], [], [], []));
        var summary = Read(zip, "summary.txt");

        summary.Should().Contain("2026-01-01")
            .And.Contain("2026-01-02")
            .And.Contain("TrackYourDay startups: 2026-01-01T23:00:00.0000000")
            .And.Contain("Totals - recorded activity: 02:00:00; breaks: 01:00:00; estimated working time: 01:00:00");
        Read(zip, "breaks.csv").Should().Contain("Revoked").And.Contain("2026-01-02T01:00:00.0000000");
    }

    [Fact]
    public void GivenRecordedData_WhenExporting_ThenZipContainsCompleteCsvAndEscapedText()
    {
        var now = new DateTime(2026, 2, 1, 9, 0, 0);
        var task = UserTask.Start(now, "Session task");
        var jira = new JiraActivity { UpstreamId = "J-1", OccurrenceDate = now, Description = "A,\"quoted\"\nline" };
        var gitlab = new GitLabActivity { UpstreamId = "G-1", OccurrenceDate = now, Description = "Commit" };
        var meeting = new EndedMeeting(Guid.NewGuid(), now, now.AddMinutes(30), "Meeting");
        meeting.SetCustomDescription("Custom title");

        var instant = new InstantActivity(Guid.NewGuid(), now, SystemStateFactory.MouseMouvedEvent(1, 2));
        using var zip = Open(HistoryExport.Create([], [], [meeting], [jira], [gitlab], [task], [instant]));

        zip.Entries.Select(e => e.FullName).Should().BeEquivalentTo(
            "activities.csv", "breaks.csv", "meetings.csv", "jira.csv", "gitlab.csv", "tasks.csv", "instant-activities.csv", "summary.txt");
        Read(zip, "jira.csv").Should().Contain("\"A,\"\"quoted\"\"\nline\"").And.Contain("\"J-1\"");
        Read(zip, "gitlab.csv").Should().Contain("\"G-1\"").And.Contain("\"Commit\"");
        Read(zip, "meetings.csv").Should().Contain("\"Meeting\",\"Custom title\"");
        Read(zip, "tasks.csv").Should().Contain("\"Session task\",\"False\"");
        Read(zip, "instant-activities.csv").Should().Contain("\"MousePositionState\"").And.Contain("Mouse position X:1, Y:2");
        Read(zip, "summary.txt").Should().Contain("Totals - recorded activity: 00:00:00; breaks: 00:00:00; estimated working time: 00:00:00");
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@SUM(1)", "'@SUM(1)")]
    [InlineData("  =1+1", "'  =1+1")]
    [InlineData("\u00a0\u0001\u200b+1", "'\u00a0\u0001\u200b+1")]
    [InlineData("\ttext", "'\ttext")]
    [InlineData(" \rtext", "' \rtext")]
    [InlineData("\n=1", "'\n=1")]
    [InlineData("＝1", "'＝1")]
    [InlineData("＋1", "'＋1")]
    [InlineData("－1", "'－1")]
    [InlineData("＠SUM(1)", "'＠SUM(1)")]
    [InlineData(" =\"a,b\"", "' =\"a,b\"")]
    [InlineData("Normal + text", "Normal + text")]
    [InlineData("  normal", "  normal")]
    [InlineData("  ", "  ")]
    [InlineData("", "")]
    public void GivenUserControlledText_WhenExporting_ThenCsvNeutralizesFormulasAndPreservesBenignText(string value, string expected)
    {
        var now = new DateTime(2026, 2, 1, 9, 0, 0);
        var jira = new JiraActivity { UpstreamId = value, OccurrenceDate = now, Description = value };
        var gitlab = new GitLabActivity { UpstreamId = value, OccurrenceDate = now, Description = value };
        using var zip = Open(HistoryExport.Create([], [], [], [jira], [gitlab], [], []));
        var escaped = expected.Replace("\"", "\"\"");
        var expectedCells = $"\"{escaped}\",\"2026-02-01T09:00:00.0000000\",\"{escaped}\"";

        Read(zip, "jira.csv").Should().Contain(expectedCells);
        Read(zip, "gitlab.csv").Should().Contain(expectedCells);
    }

    [Fact]
    public void GivenFormulaTextInOtherRecords_WhenExporting_ThenCsvNeutralizesEachDescription()
    {
        var now = new DateTime(2026, 2, 1, 9, 0, 0);
        var state = new TestState("=window title");
        var activity = new EndedActivity(now, now.AddMinutes(1), state);
        var instant = new InstantActivity(Guid.NewGuid(), now, state);
        var item = new EndedBreak(Guid.NewGuid(), now, now.AddMinutes(1), "+break");
        var meeting = new EndedMeeting(Guid.NewGuid(), now, now.AddMinutes(1), "-title");
        meeting.SetCustomDescription("@description");
        var task = UserTask.Start(now, "  =task");

        using var zip = Open(HistoryExport.Create([activity], [item], [meeting], [], [], [task], [instant]));

        Read(zip, "activities.csv").Should().Contain("\"'=window title\"");
        Read(zip, "instant-activities.csv").Should().Contain("\"'=window title\"");
        Read(zip, "breaks.csv").Should().Contain("\"'+break\"");
        Read(zip, "meetings.csv").Should().Contain("\"'-title\",\"'@description\"");
        Read(zip, "tasks.csv").Should().Contain("\"'  =task\"");
    }

    private sealed record TestState(string Description) : SystemState(Description);

    private static ZipArchive Open(byte[] data) => new(new MemoryStream(data), ZipArchiveMode.Read);

    private static string Read(ZipArchive zip, string name)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
