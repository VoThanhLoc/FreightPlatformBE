using BuildingBlocks.Application.Results;
using Vehicles.Application.Common;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Access;

/// <summary>
/// The caller's relation to one vehicle, evaluated on the loaded aggregate (so changing an id in the URL never reaches
/// another party's vehicle):
/// <list type="bullet">
/// <item><b>Manager</b>: the caller acts for the vehicle's managing party (its verified owner, or the registering party
/// until ownership is verified). Permissions come from that party's grant.</item>
/// <item><b>Operator</b>: the caller acts for the operator of an agreement in effect today that the current verified owner granted. Operators read the vehicle,
/// its inspections, its road documents and their own agreements; they never gain ownership rights.</item>
/// </list>
/// No relation: 404 (vehicle ids cannot be probed). A relation without the permission: 403. A change for a suspended or
/// closed organization: 422.
/// </summary>
public sealed class VehicleAccess
{
    private VehicleAccess(PartyGrant? manager, IReadOnlyList<PartyGrant> operators)
    {
        Manager = manager;
        Operators = operators;
    }

    public PartyGrant? Manager { get; }

    public IReadOnlyList<PartyGrant> Operators { get; }

    public bool IsRelated => Manager is not null || Operators.Count > 0;

    public bool IsManager => Manager is not null;

    public static VehicleAccess Evaluate(Vehicle vehicle, VehicleCaller caller, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        ArgumentNullException.ThrowIfNull(caller);
        var manager = caller.GrantFor(vehicle.ManagingParty);
        var operators = vehicle.AuthorizedAgreementsOn(today)
            .Select(a => caller.GrantFor(a.Operator))
            .OfType<PartyGrant>()
            .Where(g => g != manager)
            .Distinct()
            .ToList();
        return new VehicleAccess(manager, operators);
    }

    public bool ManagerCan(string permission) => Manager?.Can(permission) == true;

    public bool OperatorCan(string permission) => Operators.Any(g => g.Can(permission));

    public bool CanRead(string permission) => ManagerCan(permission) || OperatorCan(permission);

    /// <summary>
    /// The caller's vehicle-wide permissions on this vehicle, for clients to decide which actions to offer. Informational
    /// only: every use case still runs its own check. Derived from this evaluation, never persisted or put in a token:
    /// <list type="bullet">
    /// <item>Read permissions (<see cref="VehiclePermissions.ReadPermissions"/>): held through the managing party or an
    /// operator party (<see cref="CanRead"/>). Which documents and agreements an operator sees stays filtered by the use cases.</item>
    /// <item>Management permissions (<see cref="VehiclePermissions.ManagePermissions"/>): held through the managing party,
    /// and only while it is active (<see cref="RequireManagerChange"/>). An operator's right to terminate its own agreement
    /// is decided per agreement and is never listed here.</item>
    /// </list>
    /// Without a relation the list is empty. Codes are in <see cref="VehiclePermissions.All"/> order.
    /// </summary>
    public IReadOnlyList<string> EffectivePermissions() =>
        VehiclePermissions.All
            .Where(p => VehiclePermissions.ManagePermissions.Contains(p) ? RequireManagerChange(p) is null : CanRead(p))
            .ToList();

    /// <summary>The grant through which the caller is a party (owner or operator) of <paramref name="agreement"/> with <paramref name="permission"/>.</summary>
    public static PartyGrant? AgreementPartyGrant(VehicleOperatingAgreement agreement, VehicleCaller caller, string permission)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(caller);
        return new[] { caller.GrantFor(agreement.Owner), caller.GrantFor(agreement.Operator) }
            .FirstOrDefault(g => g is not null && g.Can(permission));
    }

    /// <summary>Read access: 404 without relation, 403 without the permission.</summary>
    public Error? RequireRead(string permission) =>
        !IsRelated ? VehicleErrors.NotFound
        : !CanRead(permission) ? VehicleErrors.Forbidden
        : null;

    /// <summary>A change by the managing party: 404 without relation, 403 without the permission, 422 when the party is not active.</summary>
    public Error? RequireManagerChange(string permission) =>
        !IsRelated ? VehicleErrors.NotFound
        : !ManagerCan(permission) ? VehicleErrors.Forbidden
        : !Manager!.IsActive ? VehicleErrors.PartyNotActive
        : null;
}
