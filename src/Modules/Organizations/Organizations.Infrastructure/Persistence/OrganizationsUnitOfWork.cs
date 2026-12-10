using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Organizations.Application.Abstractions;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Infrastructure.Persistence;

internal sealed class OrganizationsUnitOfWork(OrganizationsDbContext context) : IOrganizationsUnitOfWork
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public async Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        VersionOrganizationsWithChangedChildren();

        try
        {
            // SaveChanges runs all inserts/updates of the use case in one transaction: for example the organization and its
            // first OWNER, or the accepted invitation and the new membership.
            await context.SaveChangesAsync(cancellationToken);
            return SaveOutcome.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            return SaveOutcome.ConcurrencyConflict;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return SaveOutcome.UniqueConstraintViolation;
        }
    }

    public void DiscardChanges() => context.ChangeTracker.Clear();

    /// <summary>
    /// <see cref="Organization"/> is the aggregate root of its roles, members and member roles. Any change to them must also
    /// update the organization row, so its row version detects concurrent changes (two admins removing the last two
    /// owners, an actor demoted while acting, two acceptances by the same user).
    /// </summary>
    private void VersionOrganizationsWithChangedChildren()
    {
        context.ChangeTracker.DetectChanges();
        var tracker = context.ChangeTracker;

        var memberOrganizations = tracker.Entries<OrganizationMember>().ToDictionary(e => e.Entity.Id, e => e.Entity.OrganizationId);
        var changed = new HashSet<Guid>();

        foreach (var entry in tracker.Entries<OrganizationMember>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            changed.Add(entry.Entity.OrganizationId);
        }

        foreach (var entry in tracker.Entries<OrganizationRole>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            changed.Add(entry.Entity.OrganizationId);
        }

        foreach (var entry in tracker.Entries<OrganizationMemberRole>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (memberOrganizations.TryGetValue(entry.Entity.OrganizationMemberId, out var organizationId))
            {
                changed.Add(organizationId);
            }
        }

        foreach (var organization in tracker.Entries<Organization>())
        {
            if (organization.State == EntityState.Unchanged && changed.Contains(organization.Entity.Id))
            {
                organization.State = EntityState.Modified;
            }
        }
    }
}
