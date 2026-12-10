using BuildingBlocks.Domain;

namespace Vehicles.Domain.Common;

/// <summary>
/// A reference to an owner or operator in another module: an Identity user or an organization, by id only (no foreign key).
/// Persisted as a type column plus two nullable id columns of which exactly one is set.
/// </summary>
public sealed record PartyReference
{
    private PartyReference(PartyType type, Guid id)
    {
        Type = type;
        Id = id;
    }

    public PartyType Type { get; }

    public Guid Id { get; }

    public Guid? UserId => Type == PartyType.User ? Id : null;

    public Guid? OrganizationId => Type == PartyType.Organization ? Id : null;

    public static PartyReference User(Guid userId) => Create(PartyType.User, userId);

    public static PartyReference Organization(Guid organizationId) => Create(PartyType.Organization, organizationId);

    public static PartyReference Create(PartyType type, Guid id)
    {
        if (!Enum.IsDefined(type))
        {
            throw new DomainException("Party.TypeInvalid", "The party type is not valid.");
        }

        if (id == Guid.Empty)
        {
            throw new DomainException("Party.IdRequired", "The party id is required.");
        }

        return new PartyReference(type, id);
    }

    /// <summary>Rebuilds a stored reference; exactly one id must match the type (also enforced by a check constraint).</summary>
    public static PartyReference FromColumns(PartyType type, Guid? userId, Guid? organizationId) => type switch
    {
        PartyType.User when userId is { } id && organizationId is null => User(id),
        PartyType.Organization when organizationId is { } id && userId is null => Organization(id),
        _ => throw new InvalidOperationException("A stored party reference must have exactly one id matching its type."),
    };

    public override string ToString() => $"{EnumCode.ToCode(Type)}:{Id}";
}
