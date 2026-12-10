using Organizations.Application.Abstractions;
using Organizations.Domain.Audit;

namespace Organizations.Infrastructure.Persistence.Repositories;

/// <summary>Audit entries are saved in the same transaction as the change they describe.</summary>
internal sealed class OrganizationAuditLog(OrganizationsDbContext context) : IOrganizationAuditLog
{
    public void Add(OrganizationAuditEntry entry) => context.OrganizationAuditEntries.Add(entry);
}
