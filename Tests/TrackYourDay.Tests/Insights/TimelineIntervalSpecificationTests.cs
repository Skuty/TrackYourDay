using FluentAssertions;
using Microsoft.Data.Sqlite;
using TrackYourDay.Core.Insights.Timeline;
using TrackYourDay.Core.SystemTrackers;
using TrackYourDay.Core.SystemTrackers.SystemStates;

namespace TrackYourDay.Tests.Insights;

public class TimelineIntervalSpecificationTests
{
    [Fact]
    public void GivenDayRange_WhenBuildingActivityQuery_ThenSqlSelectsOverlappingDatesAndBoundaries()
    {
        var start = new DateTime(2026, 12, 20);
        var end = start.AddDays(1);
        var specification = new TimelineIntervalSpecification<EndedActivity>(
            "StartDate", "EndDate", a => a.StartDate, a => a.EndDate, start, end);

        specification.GetSqlWhereClause().Should().Contain("$.StartDate")
            .And.Contain("$.EndDate");
        specification.GetSqlParameters().Should().Contain(new KeyValuePair<string, object>("@startDate", "2026-12-20"))
            .And.Contain(new KeyValuePair<string, object>("@endDate", "2026-12-21"));
        specification.IsSatisfiedBy(Activity(start.AddDays(-1), start.AddMinutes(1))).Should().BeTrue();
        specification.IsSatisfiedBy(Activity(start.AddHours(-1), start)).Should().BeFalse("an event ending at the day-start boundary does not overlap the day");
        specification.IsSatisfiedBy(Activity(end, end.AddHours(1))).Should().BeFalse("an event starting at the next-day boundary is outside the day");
        specification.IsSatisfiedBy(Activity(start.AddHours(2), start.AddHours(1))).Should().BeTrue("invalid intervals starting in the day must be reported for omission");
    }

    [Fact]
    public void GivenUnsafeJsonPropertyName_WhenCreatingSpecification_ThenItIsRejected()
    {
        Action create = () => new TimelineIntervalSpecification<EndedActivity>(
            "StartDate') OR 1=1 --", "EndDate", a => a.StartDate, a => a.EndDate,
            new DateTime(2026, 12, 20), new DateTime(2026, 12, 21));

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void GivenSerializedIntervals_WhenApplyingSqlPredicate_ThenCrossDayAndInvalidRecordsAreRetrieved()
    {
        var start = new DateTime(2026, 12, 20);
        var specification = new TimelineIntervalSpecification<EndedActivity>(
            "StartDate", "EndDate", a => a.StartDate, a => a.EndDate, start, start.AddDays(1));
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TABLE records (DataJson TEXT NOT NULL)";
            setup.ExecuteNonQuery();
        }

        var intervals = new[]
        {
            (start.AddDays(-1).AddHours(23).AddMinutes(30), start.AddMinutes(30)),
            (start.AddHours(10), start.AddHours(11)),
            (start.AddDays(-1), start),
            (start.AddHours(11), start.AddHours(10)),
            (start.AddDays(1), start.AddDays(1).AddHours(1)),
            (start.AddDays(-1), start.AddDays(-1).AddHours(1))
        };
        foreach (var (from, to) in intervals)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = "INSERT INTO records (DataJson) VALUES (@json)";
            insert.Parameters.AddWithValue("@json", Newtonsoft.Json.JsonConvert.SerializeObject(new { StartDate = from, EndDate = to }));
            insert.ExecuteNonQuery();
        }

        using var query = connection.CreateCommand();
        query.CommandText = $"SELECT COUNT(*) FROM records WHERE {specification.GetSqlWhereClause()}";
        foreach (var (name, value) in specification.GetSqlParameters())
            query.Parameters.AddWithValue(name, value);

        Convert.ToInt32(query.ExecuteScalar()).Should().Be(4);
    }

    private static EndedActivity Activity(DateTime start, DateTime end) =>
        new(start, end, new FocusOnApplicationState("Editor"));
}
