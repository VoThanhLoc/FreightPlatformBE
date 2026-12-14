using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;

namespace Vehicles.Application.Access;

/// <summary>
/// Who may terminate an operating agreement. This is the single source of the rule, shared by the terminate use case and
/// by <c>AgreementDto.CanTerminate</c>, so the flag can never disagree with what the endpoint allows (apart from the
/// reason text, which is request input).
/// </summary>
public static class AgreementTermination
{
    /// <summary>
    /// The party the caller terminates through:
    /// <list type="bullet">
    /// <item>the vehicle's <b>current managing party</b> when the caller holds VEHICLES.AGREEMENT.MANAGE there; it takes
    /// precedence, so if that party is inactive the termination is refused even if the caller is also an agreement party;</item>
    /// <item>otherwise the agreement's <b>owner</b> party, then its <b>operator</b> party, the first where the caller holds
    /// VEHICLES.AGREEMENT.MANAGE (<see cref="VehicleAccess.AgreementPartyGrant"/>).</item>
    /// </list>
    /// Null when the caller holds the permission in none of them. Whether that party is active is checked separately.
    /// </summary>
    public static PartyGrant? GrantFor(VehicleOperatingAgreement agreement, PartyReference managingParty, VehicleCaller caller)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(caller);
        return caller.GrantFor(managingParty) is { } manager && manager.Can(VehiclePermissions.AgreementManage)
            ? manager
            : VehicleAccess.AgreementPartyGrant(agreement, caller, VehiclePermissions.AgreementManage);
    }

    /// <summary>
    /// Whether the caller can terminate the agreement on <paramref name="today"/>: every condition the terminate use case
    /// enforces, in the same order. That is: a grant (<see cref="GrantFor"/>), the grant's party is active, the vehicle is not
    /// decommissioned, and the agreement is draft, pending verification or active as of today.
    /// </summary>
    public static bool CanTerminate(VehicleOperatingAgreement agreement, PartyReference managingParty, bool vehicleDecommissioned, VehicleCaller caller, DateOnly today) =>
        GrantFor(agreement, managingParty, caller) is { IsActive: true }
        && !vehicleDecommissioned
        && agreement.IsTerminableOn(today);
}
