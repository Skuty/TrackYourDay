namespace TrackYourDay.Core.Persistence.Specifications;

public sealed class AllSpecification<T> : ISpecification<T> where T : class
{
    public string GetSqlWhereClause() => "1 = 1";

    public Dictionary<string, object> GetSqlParameters() => new();

    public bool IsSatisfiedBy(T entity) => true;
}
