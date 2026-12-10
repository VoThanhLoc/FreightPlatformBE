using Organizations.Application.Common;
using Organizations.Domain.Invitations;

namespace Organizations.Application.Abstractions;

public interface IOrganizationInvitationRepository
{
    /// <summary>The invitation (with roles) of the organization, tracked; null when it belongs to another organization.</summary>
    Task<OrganizationInvitation?> GetAsync(Guid organizationId, Guid invitationId, CancellationToken cancellationToken);

    /// <summary>The invitation whose token hashes to <paramref name="tokenHash"/>, tracked.</summary>
    Task<OrganizationInvitation?> GetByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken);

    /// <summary>The stored-as-pending invitation for the recipient (it may be past its expiry), tracked.</summary>
    Task<OrganizationInvitation?> GetPendingAsync(Guid organizationId, InvitationRecipient recipient, CancellationToken cancellationToken);

    /// <summary>
    /// Invitations of the organization, newest first, optionally filtered by status as of <paramref name="now"/> (a pending
    /// invitation past its expiry counts as expired), not tracked.
    /// </summary>
    Task<PagedResult<OrganizationInvitation>> ListAsync(Guid organizationId, InvitationStatus? status, DateTimeOffset now, PageRequest page, CancellationToken cancellationToken);

    void Add(OrganizationInvitation invitation);
}
