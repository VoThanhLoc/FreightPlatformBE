using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Addresses;
using Organizations.Domain.Audit;
using Organizations.Domain.Documents;
using Organizations.Domain.Invitations;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.UnitTests.Support;

/// <summary>
/// In-memory stand-in for the Organizations repositories, read store and unit of work. Aggregates are kept by reference,
/// so a "save" records that it happened. SQL Server behaviour (transactions, unique indexes, row versions) is covered by the
/// opt-in SQL Server integration tests.
/// </summary>
internal sealed class InMemoryOrganizationsStore :
    IOrganizationRepository,
    IOrganizationInvitationRepository,
    IOrganizationDocumentRepository,
    IOrganizationAddressRepository,
    IOrganizationAuditLog,
    IOrganizationReadStore,
    IOrganizationsUnitOfWork
{
    private readonly Queue<SaveOutcome> _plannedOutcomes = new();

    public List<Organization> Organizations { get; } = [];

    public List<OrganizationInvitation> Invitations { get; } = [];

    public List<OrganizationDocument> Documents { get; } = [];

    public List<OrganizationAddress> Addresses { get; } = [];

    public List<OrganizationAuditEntry> AuditEntries { get; } = [];

    public int SaveCount { get; private set; }

    public void PlanSaveOutcome(SaveOutcome outcome) => _plannedOutcomes.Enqueue(outcome);

    // IOrganizationRepository
    public Task<Organization?> GetAggregateAsync(Guid organizationId, CancellationToken cancellationToken) =>
        Task.FromResult(Organizations.SingleOrDefault(o => o.Id == organizationId));

    public Task<Organization?> GetProfileAsync(Guid organizationId, CancellationToken cancellationToken) => GetAggregateAsync(organizationId, cancellationToken);

    public Task<bool> CodeExistsAsync(string organizationCode, CancellationToken cancellationToken) =>
        Task.FromResult(Organizations.Any(o => o.OrganizationCode == organizationCode));

    public void Add(Organization organization) => Organizations.Add(organization);

    // IOrganizationInvitationRepository
    public Task<OrganizationInvitation?> GetAsync(Guid organizationId, Guid invitationId, CancellationToken cancellationToken) =>
        Task.FromResult(Invitations.SingleOrDefault(i => i.OrganizationId == organizationId && i.Id == invitationId));

    public Task<OrganizationInvitation?> GetByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(Invitations.SingleOrDefault(i => i.TokenHash.AsSpan().SequenceEqual(tokenHash)));

    public Task<OrganizationInvitation?> GetPendingAsync(Guid organizationId, InvitationRecipient recipient, CancellationToken cancellationToken) =>
        Task.FromResult(Invitations.SingleOrDefault(i => i.OrganizationId == organizationId && i.Status == InvitationStatus.Pending
            && i.RecipientType == recipient.Type && i.RecipientIdentifier == recipient.Identifier));

    public Task<PagedResult<OrganizationInvitation>> ListAsync(Guid organizationId, InvitationStatus? status, DateTimeOffset now, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Page(Invitations.Where(i => i.OrganizationId == organizationId && (status is null || i.StatusAt(now) == status)).OrderByDescending(i => i.CreatedAt), page));

    public void Add(OrganizationInvitation invitation) => Invitations.Add(invitation);

    // IOrganizationDocumentRepository
    Task<OrganizationDocument?> IOrganizationDocumentRepository.GetAsync(Guid organizationId, Guid documentId, CancellationToken cancellationToken) =>
        Task.FromResult(Documents.SingleOrDefault(d => d.OrganizationId == organizationId && d.Id == documentId));

    public Task<PagedResult<OrganizationDocument>> ListAsync(Guid organizationId, DocumentType? type, DocumentStatus? status, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Page(Documents.Where(d => d.OrganizationId == organizationId && (type is null || d.DocumentType == type) && (status is null || d.Status == status)).OrderByDescending(d => d.CreatedAt), page));

    public void Add(OrganizationDocument document) => Documents.Add(document);

    // IOrganizationAddressRepository
    Task<OrganizationAddress?> IOrganizationAddressRepository.GetAsync(Guid organizationId, Guid addressId, CancellationToken cancellationToken) =>
        Task.FromResult(Addresses.SingleOrDefault(a => a.OrganizationId == organizationId && a.Id == addressId));

    public Task<bool> HasRegisteredAddressAsync(Guid organizationId, Guid? exceptAddressId, CancellationToken cancellationToken) =>
        Task.FromResult(Addresses.Any(a => a.OrganizationId == organizationId && a.AddressType == AddressType.Registered && a.Id != exceptAddressId));

    public Task<PagedResult<OrganizationAddress>> ListAsync(Guid organizationId, AddressType? type, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Page(Addresses.Where(a => a.OrganizationId == organizationId && (type is null || a.AddressType == type)).OrderBy(a => a.AddressType).ThenBy(a => a.CreatedAt), page));

    public void Add(OrganizationAddress address) => Addresses.Add(address);

    public void Remove(OrganizationAddress address) => Addresses.Remove(address);

    // IOrganizationAuditLog
    public void Add(OrganizationAuditEntry entry) => AuditEntries.Add(entry);

    // IOrganizationReadStore
    public Task<OrganizationAccess?> GetAccessAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken)
    {
        var organization = Organizations.SingleOrDefault(o => o.Id == organizationId);
        var member = organization?.FindMembershipOf(userId);
        return Task.FromResult(organization is null || member is not { IsActive: true }
            ? null
            : new OrganizationAccess(organization.Id, organization.Status, member.Id, userId, organization.RoleCodesOf(member)));
    }

    public Task<PagedResult<UserOrganization>> ListOrganizationsOfUserAsync(Guid userId, OrganizationType? type, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Page(
            Organizations
                .Where(o => type is null || o.OrganizationType == type)
                .Select(o => (Organization: o, Member: o.FindMembershipOf(userId)))
                .Where(x => x.Member is { IsActive: true })
                .OrderBy(x => x.Organization.OrganizationName)
                .Select(x => new UserOrganization(x.Organization, x.Member!.Id, x.Organization.RoleCodesOf(x.Member))),
            page));

    /// <summary>Same rules as the SQL query: active only, code prefix or name fragment, ignoring case, by name then id.</summary>
    public Task<PagedResult<Organization>> SearchActiveOrganizationsAsync(string search, OrganizationType? type, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Page(
            Organizations
                .Where(o => o.Status == OrganizationStatus.Active)
                .Where(o => o.OrganizationCode.StartsWith(search, StringComparison.OrdinalIgnoreCase) || o.OrganizationName.Contains(search, StringComparison.OrdinalIgnoreCase))
                .Where(o => type is null || o.OrganizationType == type)
                .OrderBy(o => o.OrganizationName, StringComparer.Ordinal)
                .ThenBy(o => o.Id),
            page));

    public Task<PagedResult<MemberSummary>> ListMembersAsync(Guid organizationId, OrganizationMemberStatus? status, string? roleCode, PageRequest page, CancellationToken cancellationToken)
    {
        var organization = Organizations.Single(o => o.Id == organizationId);
        var members = organization.Members
            .Where(m => status is null ? m.Status != OrganizationMemberStatus.Removed : m.Status == status)
            .Select(m => Summary(organization, m))
            .Where(m => roleCode is null || m.RoleCodes.Contains(roleCode))
            .OrderBy(m => m.JoinedAt);
        return Task.FromResult(Page(members, page));
    }

    public Task<MemberSummary?> GetMemberAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var organization = Organizations.SingleOrDefault(o => o.Id == organizationId);
        var member = organization?.Members.SingleOrDefault(m => m.Id == memberId);
        return Task.FromResult(member is null ? null : Summary(organization!, member));
    }

    public Task<IReadOnlyList<OrganizationRole>> ListRolesAsync(Guid organizationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OrganizationRole>>(Organizations.Single(o => o.Id == organizationId).Roles.ToList());

    // IOrganizationsUnitOfWork
    public Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.FromResult(_plannedOutcomes.Count > 0 ? _plannedOutcomes.Dequeue() : SaveOutcome.Saved);
    }

    public void DiscardChanges()
    {
    }

    private static MemberSummary Summary(Organization organization, OrganizationMember member) =>
        new(member.Id, organization.Id, member.UserId, member.Status, organization.RoleCodesOf(member), member.JoinedAt, member.SuspendedAt, member.LeftAt, member.UpdatedAt);

    private static PagedResult<T> Page<T>(IEnumerable<T> source, PageRequest page)
    {
        var all = source.ToList();
        return new PagedResult<T>(all.Skip(page.Skip).Take(page.PageSize).ToList(), page.Page, page.PageSize, all.Count);
    }
}
