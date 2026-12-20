using System.Globalization;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;
using TrackYourDay.Core.ApplicationTrackers.Breaks;
using TrackYourDay.Core.ApplicationTrackers.GitLab;
using TrackYourDay.Core.ApplicationTrackers.Jira;
using TrackYourDay.Core.ApplicationTrackers.MsTeams;
using TrackYourDay.Core.ApplicationTrackers.UserTasks;
using TrackYourDay.Core.SystemTrackers;
using TrackYourDay.Core.SystemTrackers.SystemStates;

namespace TrackYourDay.Core.Insights.Analytics;

public static class HistoryExport
{
    public static byte[] Create(
        IReadOnlyCollection<EndedActivity> activities,
        IReadOnlyCollection<EndedBreak> breaks,
        IReadOnlyCollection<EndedMeeting> meetings,
        IReadOnlyCollection<JiraActivity> jira,
        IReadOnlyCollection<GitLabActivity> gitlab,
        IReadOnlyCollection<UserTask> tasks,
        IReadOnlyCollection<InstantActivity> instantActivities)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteCsv(zip, "activities.csv", ["id", "start", "end", "type", "description", "state_json"],
                activities.Select(a => new[] { a.Guid.ToString(), Date(a.StartDate), Date(a.EndDate), a.ActivityType.GetType().Name, a.GetDescription(), JsonConvert.SerializeObject(a.ActivityType) }));
            WriteCsv(zip, "breaks.csv", ["id", "start", "end", "description", "revoked_at"],
                breaks.Select(b => new[] { b.Guid.ToString(), Date(b.BreakStartedAt), Date(b.BreakEndedAt), b.BreakDescription, b.RevokedAt.HasValue ? Date(b.RevokedAt.Value) : "" }));
            WriteCsv(zip, "meetings.csv", ["id", "start", "end", "title", "custom_description"],
                meetings.Select(m => new[] { m.Guid.ToString(), Date(m.StartDate), Date(m.EndDate), m.Title, m.CustomDescription ?? "" }));
            WriteCsv(zip, "jira.csv", ["id", "upstream_id", "occurred_at", "description"],
                jira.Select(a => new[] { a.Guid.ToString(), a.UpstreamId, Date(a.OccurrenceDate), a.Description }));
            WriteCsv(zip, "gitlab.csv", ["id", "upstream_id", "occurred_at", "description"],
                gitlab.Select(a => new[] { a.Guid.ToString(), a.UpstreamId, Date(a.OccurrenceDate), a.Description }));
            WriteCsv(zip, "tasks.csv", ["id", "start", "end", "description", "completed"],
                tasks.Select(t => new[] { t.Guid.ToString(), Date(t.StartDate), t.IsCompleted ? Date(t.EndDate) : "", t.Description, t.IsCompleted.ToString() }));
            WriteCsv(zip, "instant-activities.csv", ["id", "occurred_at", "type", "description", "state_json"],
                instantActivities.Select(a => new[] { a.Guid.ToString(), Date(a.OccuranceDate), a.SystemState.GetType().Name, a.SystemState.ActivityDescription, JsonConvert.SerializeObject(a.SystemState) }));
            WriteSummary(zip, activities, breaks);
        }

        return output.ToArray();
    }

    private static void WriteSummary(ZipArchive zip, IReadOnlyCollection<EndedActivity> activities, IReadOnlyCollection<EndedBreak> breaks)
    {
        var days = new SortedDictionary<DateOnly, Day>();
        foreach (var activity in activities)
        {
            AddInterval(days, activity.StartDate, activity.EndDate, isBreak: false);
            if (activity.ActivityType is ApplicationStartedState)
                GetDay(days, DateOnly.FromDateTime(activity.StartDate)).Startups.Add(activity.StartDate);
        }

        foreach (var item in breaks.Where(b => b.RevokedAt is null))
            AddInterval(days, item.BreakStartedAt, item.BreakEndedAt, isBreak: true);

        using var writer = new StreamWriter(zip.CreateEntry("summary.txt").Open(), new UTF8Encoding(false));
        writer.WriteLine("TrackYourDay recorded history");
        writer.WriteLine("Times are the recorded local timestamps; startup means TrackYourDay startup, when recorded.");
        writer.WriteLine("Activity and break intervals are merged to avoid double counting. Working time is recorded system activity minus overlapping non-revoked breaks. Break time includes non-revoked breaks outside activity intervals.");
        writer.WriteLine("Meetings, Jira, GitLab and tasks are not added to working time because they may overlap system activity. Running system activities and breaks are not included. Tasks and instant activities are available only for the current application session; older ones were not persisted.");
        writer.WriteLine("CSV files may contain sensitive window titles and activity descriptions. Review before sharing; spreadsheet applications may interpret cells as formulas.");
        writer.WriteLine();

        TimeSpan totalActivity = TimeSpan.Zero, totalBreak = TimeSpan.Zero, totalWork = TimeSpan.Zero;
        foreach (var (date, day) in days)
        {
            var activityIntervals = Merge(day.Activities);
            var breakIntervals = Merge(day.Breaks);
            var activityTime = Duration(activityIntervals);
            var breakTime = Duration(breakIntervals);
            var overlap = TimeSpan.Zero;
            foreach (var activity in activityIntervals)
                foreach (var b in breakIntervals)
                {
                    var start = activity.Start > b.Start ? activity.Start : b.Start;
                    var end = activity.End < b.End ? activity.End : b.End;
                    if (end > start) overlap += end - start;
                }

            var work = activityTime - overlap;
            totalActivity += activityTime;
            totalBreak += breakTime;
            totalWork += work;
            writer.WriteLine(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            writer.WriteLine($"  First recorded activity: {(activityIntervals.Count == 0 ? "not recorded" : Date(activityIntervals[0].Start))}");
            writer.WriteLine($"  Last recorded activity: {(activityIntervals.Count == 0 ? "not recorded" : Date(activityIntervals[^1].End))}");
            writer.WriteLine($"  TrackYourDay startups: {(day.Startups.Count == 0 ? "not recorded" : string.Join(", ", day.Startups.OrderBy(d => d).Select(Date)))}");
            writer.WriteLine($"  Recorded activity: {activityTime:c}; breaks: {breakTime:c}; estimated working time: {work:c}");
        }

        writer.WriteLine();
        writer.WriteLine($"Totals - recorded activity: {totalActivity:c}; breaks: {totalBreak:c}; estimated working time: {totalWork:c}");
    }

    private static void AddInterval(SortedDictionary<DateOnly, Day> days, DateTime start, DateTime end, bool isBreak)
    {
        while (start < end)
        {
            var day = GetDay(days, DateOnly.FromDateTime(start));
            var boundary = start.Date == DateTime.MaxValue.Date ? end : start.Date.AddDays(1);
            var partEnd = end < boundary ? end : boundary;
            (isBreak ? day.Breaks : day.Activities).Add((start, partEnd));
            start = partEnd;
        }
    }

    private static Day GetDay(SortedDictionary<DateOnly, Day> days, DateOnly date)
    {
        if (!days.TryGetValue(date, out var day))
            days.Add(date, day = new Day());
        return day;
    }

    private static List<(DateTime Start, DateTime End)> Merge(List<(DateTime Start, DateTime End)> intervals)
    {
        var result = new List<(DateTime Start, DateTime End)>();
        foreach (var interval in intervals.OrderBy(i => i.Start))
        {
            if (result.Count == 0 || interval.Start > result[^1].End)
                result.Add(interval);
            else if (interval.End > result[^1].End)
                result[^1] = (result[^1].Start, interval.End);
        }
        return result;
    }

    private static TimeSpan Duration(IEnumerable<(DateTime Start, DateTime End)> intervals) =>
        intervals.Aggregate(TimeSpan.Zero, (total, interval) => total + (interval.End - interval.Start));

    private static string Date(DateTime value) => value.ToString("O", CultureInfo.InvariantCulture);

    private static void WriteCsv(ZipArchive zip, string name, string[] headers, IEnumerable<string[]> rows)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(true));
        WriteRow(headers);
        foreach (var row in rows) WriteRow(row);

        void WriteRow(IEnumerable<string> cells) =>
            writer.WriteLine(string.Join(",", cells.Select(cell => $"\"{NeutralizeFormula(cell).Replace("\"", "\"\"")}\"")));
    }

    private static string NeutralizeFormula(string cell)
    {
        foreach (var character in cell)
        {
            if (character is '\t' or '\r' or '\n')
                return "'" + cell;
            if (char.IsWhiteSpace(character) || char.IsControl(character) ||
                char.GetUnicodeCategory(character) == UnicodeCategory.Format)
                continue;

            return character is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠'
                ? "'" + cell
                : cell;
        }

        return cell;
    }

    private sealed class Day
    {
        public List<(DateTime Start, DateTime End)> Activities { get; } = new();
        public List<(DateTime Start, DateTime End)> Breaks { get; } = new();
        public List<DateTime> Startups { get; } = new();
    }
}
