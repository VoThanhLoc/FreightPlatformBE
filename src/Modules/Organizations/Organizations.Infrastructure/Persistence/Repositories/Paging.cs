using Microsoft.EntityFrameworkCore;
using Organizations.Application.Common;
using Organizations.Domain.Roles;

namespace Organizations.Infrastructure.Persistence.Repositories;

internal static class Paging
{
    /// <summary>Counts and pages an ordered query (two round trips: COUNT, then the page).</summary>
    public static async Task<PagedResult<T>> ToPagedAsync<T>(this IQueryable<T> ordered, PageRequest page, CancellationToken cancellationToken)
    {
        var total = await ordered.CountAsync(cancellationToken);
        var items = total == 0 ? [] : await ordered.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        return new PagedResult<T>(items, page.Page, page.PageSize, total);
    }

    /// <summary>Role codes ordered like <c>Organization.RoleCodesOf</c>: highest rank first.</summary>
    public static IReadOnlyList<string> OrderByRank(this IEnumerable<string> roleCodes) =>
        roleCodes
            .OrderByDescending(code => OrganizationRolePolicy.Ranks.GetValueOrDefault(code))
            .ThenBy(code => code, StringComparer.Ordinal)
            .ToList();
}
