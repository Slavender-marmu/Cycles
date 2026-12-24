namespace BicycleRacing.Services.Models.Results;

public sealed class PaginatedResult<T>
{
    public IReadOnlyList<T> Items { get; }
    public int TotalCount { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalPages { get; }
    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;

    public PaginatedResult(IReadOnlyList<T> matches, int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        TotalCount = matches.Count;
        PageSize = pageSize;
        TotalPages = (int)Math.Ceiling((double)TotalCount / PageSize);
        Page = Math.Clamp(page, 1, Math.Max(1, TotalPages));
        Items = matches.Skip((Page - 1) * PageSize).Take(PageSize).ToArray();
    }
}
