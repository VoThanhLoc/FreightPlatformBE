namespace Vehicles.Application.Common;

/// <summary>One page of a collection and the total number of items matching the filter.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public PagedResult<TOut> Map<TOut>(Func<T, TOut> map) => new(Items.Select(map).ToList(), Page, PageSize, TotalCount);
}

public static class Paging
{
    /// <summary>Pages an in-memory, already ordered sequence (records of one vehicle aggregate).</summary>
    public static PagedResult<T> ToPaged<T>(this IReadOnlyList<T> ordered, PageRequest page)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        ArgumentNullException.ThrowIfNull(page);
        return new PagedResult<T>(ordered.Skip(page.Skip).Take(page.PageSize).ToList(), page.Page, page.PageSize, ordered.Count);
    }
}
