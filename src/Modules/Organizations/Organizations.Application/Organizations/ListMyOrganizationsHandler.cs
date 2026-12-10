using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Common;
using Organizations.Domain.Organizations;

namespace Organizations.Application.Organizations;

/// <summary>Organizations in which the current user has an active membership, with their roles in each.</summary>
public sealed class ListMyOrganizationsHandler(IOrganizationReadStore readStore, ICurrentUser currentUser)
{
    public async Task<Result<PagedResult<OrganizationDto>>> HandleAsync(string? type, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Listing organizations requires an authenticated user.");

        OrganizationType? typeFilter = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!EnumCode.TryParse<OrganizationType>(type, out var parsed))
            {
                return Result.Failure<PagedResult<OrganizationDto>>(OrganizationErrors.TypeInvalid);
            }

            typeFilter = parsed;
        }

        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationDto>>(paging.Error);
        }

        var organizations = await readStore.ListOrganizationsOfUserAsync(userId, typeFilter, paging.Value, cancellationToken);
        return Result.Success(organizations.Map(o => OrganizationDto.From(o.Organization, o.MemberId, o.RoleCodes)));
    }
}
