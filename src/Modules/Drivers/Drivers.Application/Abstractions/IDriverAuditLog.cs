using Drivers.Domain.Audit;

namespace Drivers.Application.Abstractions;

/// <summary>Adds audit entries to the current unit of work (written in the same transaction as the change).</summary>
public interface IDriverAuditLog
{
    void Add(DriverAuditEntry entry);
}
