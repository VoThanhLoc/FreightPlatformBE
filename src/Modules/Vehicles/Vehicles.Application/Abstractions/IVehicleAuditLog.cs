using Vehicles.Domain.Audit;

namespace Vehicles.Application.Abstractions;

/// <summary>Adds audit entries to the current unit of work (written in the same transaction as the change).</summary>
public interface IVehicleAuditLog
{
    void Add(VehicleAuditEntry entry);
}
