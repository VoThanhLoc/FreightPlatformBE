using Microsoft.EntityFrameworkCore;
using Vehicles.Application.Common;

namespace Vehicles.Infrastructure.Persistence.Repositories;

internal static class QueryPaging
{
    /// <summary>Counts and pages an ordered query (two round trips: COUNT, then the page).</summary>
    public static async Task<PagedResult<T>> ToPagedAsync<T>(this IQueryable<T> ordered, PageRequest page, CancellationToken cancellationToken)
    {
        var total = await ordered.CountAsync(cancellationToken);
        var items = total == 0 ? [] : await ordered.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        return new PagedResult<T>(items, page.Page, page.PageSize, total);
    }
}
