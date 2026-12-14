using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Common;
using Organizations.Domain.Organizations;

namespace Organizations.Application.Organizations;

/// <summary>
/// Searches <b>active</b> organizations by code prefix or name fragment (case-insensitive, trimmed search text of 2 to 100
/// characters), optionally of one type, by name then id, at most <see cref="MaxPageSize"/> per page. Membership is not
/// required: this directory serves choosing another organization as a party. Who may call it is decided by the host; a
/// result is only a suggestion, and the use case that receives the id re-validates the organization.
/// </summary>
public sealed class SearchOrganizationDirectoryHandler(IOrganizationReadStore readStore)
{
    public const int SearchMinLength = 2;
    public const int SearchMaxLength = 100;
    public const int MaxPageSize = 20;

    public async Task<Result<PagedResult<OrganizationLookupDto>>> HandleAsync(string? search, string? type, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var term = search?.Trim();
        if (term is null || term.Length is < SearchMinLength or > SearchMaxLength)
        {
            return Result.Failure<PagedResult<OrganizationLookupDto>>(OrganizationErrors.DirectorySearchInvalid);
        }

        OrganizationType? typeFilter = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!EnumCode.TryParse<OrganizationType>(type, out var parsed))
            {
                return Result.Failure<PagedResult<OrganizationLookupDto>>(OrganizationErrors.TypeInvalid);
            }

            typeFilter = parsed;
        }

        var paging = PageRequest.Create(page, pageSize, MaxPageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationLookupDto>>(paging.Error);
        }

        var organizations = await readStore.SearchActiveOrganizationsAsync(term, typeFilter, paging.Value, cancellationToken);
        return Result.Success(organizations.Map(OrganizationLookupDto.From));
    }
}
