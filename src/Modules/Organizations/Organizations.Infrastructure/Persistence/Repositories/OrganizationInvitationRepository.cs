using Microsoft.EntityFrameworkCore;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Invitations;

namespace Organizations.Infrastructure.Persistence.Repositories;

internal sealed class OrganizationInvitationRepository(OrganizationsDbContext context) : IOrganizationInvitationRepository
{
    public Task<OrganizationInvitation?> GetAsync(Guid organizationId, Guid invitationId, CancellationToken cancellationToken) =>
        context.OrganizationInvitations.Include(i => i.Roles)
            .SingleOrDefaultAsync(i => i.Id == invitationId && i.OrganizationId == organizationId, cancellationToken);

    public Task<OrganizationInvitation?> GetByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken) =>
        context.OrganizationInvitations.Include(i => i.Roles).SingleOrDefaultAsync(i => i.TokenHash == tokenHash, cancellationToken);

    public Task<OrganizationInvitation?> GetPendingAsync(Guid organizationId, InvitationRecipient recipient, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        return context.OrganizationInvitations.Include(i => i.Roles).SingleOrDefaultAsync(
            i => i.OrganizationId == organizationId && i.Status == InvitationStatus.Pending
                && i.RecipientType == recipient.Type && i.RecipientIdentifier == recipient.Identifier,
            cancellationToken);
    }

    /// <summary>Status filters use the effective status: a pending invitation past its expiry counts as EXPIRED.</summary>
    public Task<PagedResult<OrganizationInvitation>> ListAsync(Guid organizationId, InvitationStatus? status, DateTimeOffset now, PageRequest page, CancellationToken cancellationToken)
    {
        var query = context.OrganizationInvitations.AsNoTracking().Include(i => i.Roles).Where(i => i.OrganizationId == organizationId);
        query = status switch
        {
            null => query,
            InvitationStatus.Pending => query.Where(i => i.Status == InvitationStatus.Pending && i.ExpiresAt > now),
            InvitationStatus.Expired => query.Where(i => i.Status == InvitationStatus.Expired || (i.Status == InvitationStatus.Pending && i.ExpiresAt <= now)),
            _ => query.Where(i => i.Status == status),
        };

        return query.OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id).ToPagedAsync(page, cancellationToken);
    }

    public void Add(OrganizationInvitation invitation) => context.OrganizationInvitations.Add(invitation);
}
