using BuildingBlocks.Domain;
using Organizations.Domain.Members;
using Organizations.Domain.Roles;

namespace Organizations.Domain.Organizations;

/// <summary>
/// A business (shipper, transport company, warehouse operator, ...) with its roles and members. The aggregate protects the
/// invariants that span members:
/// <list type="bullet">
/// <item>An organization is created together with its default roles and its creator's OWNER membership (one transaction).</item>
/// <item>A user has at most one current (active or suspended) membership per organization.</item>
/// <item>There is always at least one active member holding OWNER; OWNER moves only through <see cref="TransferOwnership"/>.</item>
/// <item>Every member keeps at least one role.</item>
/// <item>Only an <see cref="OrganizationStatus.Active"/> organization accepts changes.</item>
/// </list>
/// Concurrency: persistence versions the organization row on every change of the aggregate (including member and role
/// rows), so two concurrent membership or ownership changes cannot both commit.
/// </summary>
public sealed class Organization : AggregateRoot<Guid>
{
    public const int CodeMinLength = 3;
    public const int CodeMaxLength = 32;

    private readonly List<OrganizationRole> _roles = [];
    private readonly List<OrganizationMember> _members = [];

    // Also used by EF Core when materializing; the remaining properties are set from the database.
    private Organization(Guid id, string organizationCode, string organizationName, OrganizationType organizationType, Guid createdByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        OrganizationCode = organizationCode;
        OrganizationName = organizationName;
        OrganizationType = organizationType;
        CreatedByUserId = createdByUserId;
        Status = OrganizationStatus.Active;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    /// <summary>Unique, human-readable code (upper-case letters, digits and dashes).</summary>
    public string OrganizationCode { get; private set; }

    public string OrganizationName { get; private set; }

    public OrganizationType OrganizationType { get; private set; }

    public string? TaxCode { get; private set; }

    public string? Email { get; private set; }

    public string? PhoneNumber { get; private set; }

    public OrganizationStatus Status { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<OrganizationRole> Roles => _roles.AsReadOnly();

    /// <summary>Current members (persistence loads active and suspended ones; removed memberships are history).</summary>
    public IReadOnlyCollection<OrganizationMember> Members => _members.AsReadOnly();

    public bool IsActive => Status == OrganizationStatus.Active;

    /// <summary>Upper-case form of a valid organization code (3–32 letters, digits or dashes, starting and ending with a letter or digit), or null.</summary>
    public static string? NormalizeCode(string? code)
    {
        var value = code?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(value) || value.Length is < CodeMinLength or > CodeMaxLength
            || !value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            || value[0] == '-' || value[^1] == '-' || value.Contains("--", StringComparison.Ordinal))
        {
            return null;
        }

        return value;
    }

    /// <summary>Creates an organization with the default roles and <paramref name="creatorUserId"/> as its active OWNER.</summary>
    public static Organization Create(string organizationCode, OrganizationDetails details, Guid creatorUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        var code = NormalizeCode(organizationCode)
            ?? throw new DomainException("Organization.CodeInvalid", "The organization code is not valid.");
        if (creatorUserId == Guid.Empty)
        {
            throw new DomainException("Organization.CreatorRequired", "An organization needs a creator.");
        }

        var organization = new Organization(Guid.CreateVersion7(), code, details.Name, details.Type, creatorUserId, now);
        organization.ApplyDetails(details);
        organization.EnsureDefaultRoles(now);

        var owner = OrganizationMember.Create(organization.Id, creatorUserId, now);
        owner.AddRole(organization.RequireRole(OrganizationRoleCodes.Owner).Id, creatorUserId, now);
        organization._members.Add(owner);
        return organization;
    }

    /// <summary>Adds any missing default role. Idempotent; returns the number of roles added.</summary>
    public int EnsureDefaultRoles(DateTimeOffset now)
    {
        var added = 0;
        foreach (var code in OrganizationRoleCodes.All)
        {
            if (FindRole(code) is null)
            {
                _roles.Add(OrganizationRole.CreateDefault(Id, code, now));
                added++;
            }
        }

        return added;
    }

    public void UpdateDetails(OrganizationDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        EnsureActive();
        ApplyDetails(details);
        UpdatedAt = now;
    }

    public void Suspend(DateTimeOffset now)
    {
        if (Status != OrganizationStatus.Active)
        {
            throw new DomainException("Organization.NotActive", "Only an active organization can be suspended.");
        }

        Status = OrganizationStatus.Suspended;
        UpdatedAt = now;
    }

    public void Reactivate(DateTimeOffset now)
    {
        if (Status != OrganizationStatus.Suspended)
        {
            throw new DomainException("Organization.NotSuspended", "Only a suspended organization can be reactivated.");
        }

        Status = OrganizationStatus.Active;
        UpdatedAt = now;
    }

    public void Close(DateTimeOffset now)
    {
        if (Status == OrganizationStatus.Closed)
        {
            throw new DomainException("Organization.AlreadyClosed", "The organization is already closed.");
        }

        Status = OrganizationStatus.Closed;
        UpdatedAt = now;
    }

    /// <exception cref="DomainException">The organization is suspended or closed.</exception>
    public void EnsureActive()
    {
        if (!IsActive)
        {
            throw new DomainException("Organization.NotActive", "The organization is not active, so it cannot be changed.");
        }
    }

    public OrganizationRole? FindRole(string code) => _roles.SingleOrDefault(r => string.Equals(r.Code, code, StringComparison.Ordinal));

    public OrganizationRole? FindRole(Guid roleId) => _roles.SingleOrDefault(r => r.Id == roleId);

    /// <summary>A current (active or suspended) membership by id.</summary>
    public OrganizationMember? FindMember(Guid memberId) =>
        _members.SingleOrDefault(m => m.Id == memberId && m.Status != OrganizationMemberStatus.Removed);

    /// <summary>The user's current (active or suspended) membership, if any.</summary>
    public OrganizationMember? FindMembershipOf(Guid userId) =>
        _members.SingleOrDefault(m => m.UserId == userId && m.Status != OrganizationMemberStatus.Removed);

    public IReadOnlyList<string> RoleCodesOf(OrganizationMember member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return member.Roles
            .Select(assignment => FindRole(assignment.OrganizationRoleId)?.Code)
            .OfType<string>()
            .OrderByDescending(code => OrganizationRolePolicy.Ranks.GetValueOrDefault(code))
            .ThenBy(code => code, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Adds <paramref name="userId"/> as an active member with the given roles (for example when an invitation is accepted).
    /// OWNER cannot be granted this way.
    /// </summary>
    public OrganizationMember AddMember(Guid userId, IReadOnlyCollection<Guid> roleIds, Guid? grantedByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        EnsureActive();
        if (userId == Guid.Empty)
        {
            throw new DomainException("OrganizationMember.UserRequired", "A member must reference a user.");
        }

        if (FindMembershipOf(userId) is not null)
        {
            throw new DomainException("OrganizationMember.AlreadyMember", "The user is already a member of this organization.");
        }

        if (roleIds.Count == 0)
        {
            throw new DomainException("OrganizationMember.RoleRequired", "A member needs at least one role.");
        }

        var roles = roleIds.Distinct().Select(id => FindRole(id)
            ?? throw new DomainException("OrganizationRole.NotFound", "The role does not belong to this organization.")).ToList();
        if (roles.Any(r => r.Code == OrganizationRoleCodes.Owner))
        {
            throw new DomainException("OrganizationRole.OwnerRequiresTransfer", "The OWNER role can only be granted by an ownership transfer.");
        }

        var member = OrganizationMember.Create(Id, userId, now);
        foreach (var role in roles)
        {
            member.AddRole(role.Id, grantedByUserId, now);
        }

        _members.Add(member);
        UpdatedAt = now;
        return member;
    }

    public void SuspendMember(Guid memberId, DateTimeOffset now)
    {
        EnsureActive();
        var member = RequireMember(memberId);
        EnsureNotLastActiveOwner(member);
        member.Suspend(now);
        UpdatedAt = now;
    }

    public void ReactivateMember(Guid memberId, DateTimeOffset now)
    {
        EnsureActive();
        RequireMember(memberId).Reactivate(now);
        UpdatedAt = now;
    }

    public void RemoveMember(Guid memberId, DateTimeOffset now)
    {
        EnsureActive();
        var member = RequireMember(memberId);
        EnsureNotLastActiveOwner(member);
        member.Remove(now);
        UpdatedAt = now;
    }

    /// <summary>Assigns a role to a current member. Idempotent: returns false when the member already had it.</summary>
    public bool AssignRole(Guid memberId, string roleCode, Guid assignedByUserId, DateTimeOffset now)
    {
        EnsureActive();
        var member = RequireMember(memberId);
        var role = RequireRole(roleCode);
        if (role.Code == OrganizationRoleCodes.Owner)
        {
            throw new DomainException("OrganizationRole.OwnerRequiresTransfer", "The OWNER role can only be granted by an ownership transfer.");
        }

        var changed = member.AddRole(role.Id, assignedByUserId, now);
        if (changed)
        {
            UpdatedAt = now;
        }

        return changed;
    }

    /// <summary>Removes a role from a current member. Returns false when the member did not have it.</summary>
    public bool RemoveRole(Guid memberId, string roleCode, DateTimeOffset now)
    {
        EnsureActive();
        var member = RequireMember(memberId);
        var role = RequireRole(roleCode);
        if (!member.HasRole(role.Id))
        {
            return false;
        }

        if (role.Code == OrganizationRoleCodes.Owner)
        {
            throw new DomainException("OrganizationRole.OwnerRequiresTransfer", "The OWNER role can only be moved by an ownership transfer.");
        }

        if (member.Roles.Count == 1)
        {
            throw new DomainException("OrganizationMember.RoleRequired", "A member needs at least one role. Assign another role first.");
        }

        member.RemoveRole(role.Id, now);
        UpdatedAt = now;
        return true;
    }

    /// <summary>
    /// Moves OWNER from <paramref name="currentOwnerUserId"/> (an active OWNER) to the active member
    /// <paramref name="newOwnerMemberId"/>. The previous owner keeps an ADMIN role. Returns the new owner's membership.
    /// </summary>
    public OrganizationMember TransferOwnership(Guid currentOwnerUserId, Guid newOwnerMemberId, DateTimeOffset now)
    {
        EnsureActive();
        var ownerRole = RequireRole(OrganizationRoleCodes.Owner);
        var currentOwner = FindMembershipOf(currentOwnerUserId);
        if (currentOwner is not { IsActive: true } || !currentOwner.HasRole(ownerRole.Id))
        {
            throw new DomainException("Organization.NotOwner", "Only an active owner can transfer ownership.");
        }

        var newOwner = RequireMember(newOwnerMemberId);
        if (newOwner.Id == currentOwner.Id)
        {
            throw new DomainException("Organization.TransferToSelf", "Ownership cannot be transferred to the current owner.");
        }

        if (!newOwner.IsActive)
        {
            throw new DomainException("Organization.TransferTargetNotActive", "Ownership can only be transferred to an active member.");
        }

        newOwner.AddRole(ownerRole.Id, currentOwnerUserId, now);
        currentOwner.AddRole(RequireRole(OrganizationRoleCodes.Admin).Id, currentOwnerUserId, now);
        currentOwner.RemoveRole(ownerRole.Id, now);
        UpdatedAt = now;
        return newOwner;
    }

    public int CountActiveOwners()
    {
        var ownerRole = FindRole(OrganizationRoleCodes.Owner);
        return ownerRole is null ? 0 : _members.Count(m => m.IsActive && m.HasRole(ownerRole.Id));
    }

    private void ApplyDetails(OrganizationDetails details)
    {
        OrganizationName = details.Name;
        OrganizationType = details.Type;
        TaxCode = details.TaxCode;
        Email = details.Email;
        PhoneNumber = details.PhoneNumber;
    }

    private void EnsureNotLastActiveOwner(OrganizationMember member)
    {
        var ownerRole = RequireRole(OrganizationRoleCodes.Owner);
        if (member.IsActive && member.HasRole(ownerRole.Id) && CountActiveOwners() <= 1)
        {
            throw new DomainException("Organization.LastOwner", "The last active owner cannot be suspended or removed. Transfer ownership first.");
        }
    }

    private OrganizationMember RequireMember(Guid memberId) =>
        FindMember(memberId) ?? throw new DomainException("OrganizationMember.NotFound", "The member was not found in this organization.");

    private OrganizationRole RequireRole(string code) =>
        FindRole(code) ?? throw new DomainException("OrganizationRole.NotFound", "The role does not exist in this organization.");
}
