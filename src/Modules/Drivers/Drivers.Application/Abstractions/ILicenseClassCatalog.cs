using Drivers.Domain.LicenseClasses;

namespace Drivers.Application.Abstractions;

/// <summary>The licence classes (master data in schema <c>drivers</c>).</summary>
public interface ILicenseClassCatalog
{
    Task<IReadOnlyList<LicenseClass>> GetAllAsync(CancellationToken cancellationToken);
}
