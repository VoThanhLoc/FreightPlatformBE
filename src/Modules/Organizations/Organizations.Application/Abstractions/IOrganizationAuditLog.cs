using Organizations.Domain.Audit;

namespace Organizations.Application.Abstractions;

/// <summary>Appends audit entries; they are committed with the use case's other changes, in the same transaction.</summary>
public interface IOrganizationAuditLog
{
    void Add(OrganizationAuditEntry entry);
}
