using BuildingBlocks.Application.Results;
using BuildingBlocks.Contracts;
using Drivers.Application.Access;
using Drivers.Contracts;

namespace Drivers.Application.Affiliations;

/// <summary>
/// Implements <see cref="IDriverAffiliationAuthorization"/> with the same check as <see cref="AffiliationHandler.CreateAsync"/>
/// (<see cref="DriverCaller.RequireOrganizationChange"/> with <see cref="DriverPermissions.AffiliationManage"/>), so the two
/// can never disagree about who may manage an organization's affiliations.
/// </summary>
public sealed class AffiliationManagementAuthorization(DriverCallerResolver callers) : IDriverAffiliationAuthorization
{
    public async Task<ResourceAccessResult> AuthorizeAffiliationManagementAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var caller = await callers.ResolveAsync(cancellationToken);
        var grant = caller.RequireOrganizationChange(organizationId, DriverPermissions.AffiliationManage);
        return grant.IsSuccess ? ResourceAccessResult.Allowed : Denied(grant.Error);
    }

    private static ResourceAccessResult Denied(Error error) => error.Type switch
    {
        ErrorType.NotFound => ResourceAccessResult.Denied(ResourceAccessOutcome.NotFound, error.Code, error.Message),
        ErrorType.Forbidden => ResourceAccessResult.Denied(ResourceAccessOutcome.Forbidden, error.Code, error.Message),
        ErrorType.Failure => ResourceAccessResult.Denied(ResourceAccessOutcome.Rejected, error.Code, error.Message),
        _ => throw new InvalidOperationException($"Unexpected access error type {error.Type} ({error.Code})."),
    };
}
