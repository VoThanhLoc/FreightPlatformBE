using BuildingBlocks.Application.Results;
using BuildingBlocks.Contracts;
using Drivers.Contracts;
using Vehicles.Contracts;

namespace Freight.Api.Authorization;

/// <summary>
/// Authorizes the party lookups (user lookup, organization directory) against the resource the caller is working on,
/// never against a global permission: these business permissions are party-scoped and are evaluated by the module that
/// owns them, through its public contract.
/// <list type="bullet">
/// <item><c>vehicleId</c>: the caller may manage that vehicle's operating agreements (<c>VEHICLES.AGREEMENT.MANAGE</c> in its
/// managing party, which is active), as decided by <see cref="IVehicleAgreementAuthorization"/>.</item>
/// <item><c>organizationId</c>: the caller may manage that organization's driver affiliations
/// (<c>DRIVERS.AFFILIATION.MANAGE</c>, active organization), as decided by <see cref="IDriverAffiliationAuthorization"/>.</item>
/// </list>
/// Denials keep the owning module's code, message and category (404 hidden resource, 403 missing permission, 422 inactive
/// party). Global roles, including PLATFORM_ADMIN, play no part.
/// </summary>
public sealed class LookupContextAuthorizer(IVehicleAgreementAuthorization vehicles, IDriverAffiliationAuthorization drivers)
{
    public static readonly Error ContextInvalid = Error.Validation("Lookup.ContextInvalid", "Exactly one of vehicleId or organizationId is required.");

    /// <summary>Exactly one context: <paramref name="vehicleId"/> or <paramref name="organizationId"/>.</summary>
    public async Task<Result> AuthorizeAsync(Guid? vehicleId, Guid? organizationId, CancellationToken cancellationToken) =>
        (vehicleId, organizationId) switch
        {
            ({ } vehicle, null) => await AuthorizeVehicleAgreementsAsync(vehicle, cancellationToken),
            (null, { } organization) => ToResult(await drivers.AuthorizeAffiliationManagementAsync(organization, cancellationToken)),
            _ => Result.Failure(ContextInvalid),
        };

    public async Task<Result> AuthorizeVehicleAgreementsAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        ToResult(await vehicles.AuthorizeAgreementManagementAsync(vehicleId, cancellationToken));

    internal static Result ToResult(ResourceAccessResult access)
    {
        ArgumentNullException.ThrowIfNull(access);
        if (access.IsAllowed)
        {
            return Result.Success();
        }

        var code = access.ErrorCode ?? throw new InvalidOperationException("A denial must carry an error code.");
        var message = access.ErrorMessage ?? throw new InvalidOperationException("A denial must carry an error message.");
        return Result.Failure(access.Outcome switch
        {
            ResourceAccessOutcome.NotFound => Error.NotFound(code, message),
            ResourceAccessOutcome.Forbidden => Error.Forbidden(code, message),
            ResourceAccessOutcome.Rejected => Error.Failure(code, message),
            _ => throw new InvalidOperationException($"Unexpected access outcome {access.Outcome}."),
        });
    }
}
