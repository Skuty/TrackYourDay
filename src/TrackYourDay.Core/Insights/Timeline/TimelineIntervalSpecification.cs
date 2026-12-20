using TrackYourDay.Core.Persistence.Specifications;

namespace TrackYourDay.Core.Insights.Timeline;

public sealed class TimelineIntervalSpecification<T> : ISpecification<T> where T : class
{
    private readonly string startProperty;
    private readonly string endProperty;
    private readonly Func<T, DateTime> getStart;
    private readonly Func<T, DateTime> getEnd;
    private readonly DateTime start;
    private readonly DateTime end;

    public TimelineIntervalSpecification(
        string startProperty,
        string endProperty,
        Func<T, DateTime> getStart,
        Func<T, DateTime> getEnd,
        DateTime start,
        DateTime end)
    {
        this.startProperty = ValidateProperty(startProperty, nameof(startProperty));
        this.endProperty = ValidateProperty(endProperty, nameof(endProperty));
        this.getStart = getStart ?? throw new ArgumentNullException(nameof(getStart));
        this.getEnd = getEnd ?? throw new ArgumentNullException(nameof(getEnd));
        if (start >= end)
            throw new ArgumentException("The selected timeline range must have a positive duration.", nameof(end));
        this.start = start;
        this.end = end;
    }

    public string GetSqlWhereClause() =>
        $"((date(json_extract(DataJson, '$.{startProperty}')) < @endDate AND date(json_extract(DataJson, '$.{endProperty}')) >= @startDate) " +
        $"OR (date(json_extract(DataJson, '$.{startProperty}')) >= @startDate AND date(json_extract(DataJson, '$.{startProperty}')) < @endDate))";

    public Dictionary<string, object> GetSqlParameters() => new()
    {
        ["@startDate"] = start.ToString("yyyy-MM-dd"),
        ["@endDate"] = end.ToString("yyyy-MM-dd")
    };

    public bool IsSatisfiedBy(T entity)
    {
        var itemStart = getStart(entity);
        var itemEnd = getEnd(entity);
        return (itemStart < end && itemEnd > start) ||
            (itemEnd < itemStart && itemStart >= start && itemStart < end);
    }

    private static string ValidateProperty(string property, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(property, parameterName);
        if (property.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            throw new ArgumentException("JSON property names may contain only ASCII letters, digits, and underscores.", parameterName);
        return property;
    }
}
