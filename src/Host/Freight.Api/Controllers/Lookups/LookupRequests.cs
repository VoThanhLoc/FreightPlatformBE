using System.ComponentModel.DataAnnotations;

namespace Freight.Api.Controllers.Lookups;

// Query-string requests of the party lookups. Transport-level validation only (presence, exclusivity, size caps); formats
// and search rules are checked by the use cases, which return ProblemDetails with an errorCode.

/// <param name="Email">Exact e-mail address. Exactly one of <paramref name="Email"/> and <paramref name="PhoneNumber"/>.</param>
/// <param name="PhoneNumber">Exact phone number in E.164 form, for example <c>+84901234567</c>.</param>
/// <param name="VehicleId">Context for operating agreements. Exactly one of <paramref name="VehicleId"/> and <paramref name="OrganizationId"/>.</param>
/// <param name="OrganizationId">Context for driver affiliations.</param>
public sealed record UserLookupRequest(
    [StringLength(254)] string? Email,
    [StringLength(32)] string? PhoneNumber,
    Guid? VehicleId,
    Guid? OrganizationId) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Email) == string.IsNullOrWhiteSpace(PhoneNumber))
        {
            yield return new ValidationResult("Exactly one of email or phoneNumber is required.", [nameof(Email), nameof(PhoneNumber)]);
        }

        if (VehicleId.HasValue == OrganizationId.HasValue)
        {
            yield return new ValidationResult("Exactly one of vehicleId or organizationId is required.", [nameof(VehicleId), nameof(OrganizationId)]);
        }
    }
}

/// <param name="VehicleId">Context: the vehicle the caller is creating an operating agreement for.</param>
/// <param name="Search">Code prefix or name fragment, 2 to 100 characters after trimming (checked by the use case).</param>
/// <param name="Type">Optional organization type.</param>
public sealed record OrganizationDirectoryRequest(
    [Required] Guid? VehicleId,
    string? Search,
    [StringLength(40)] string? Type,
    int? Page,
    int? PageSize);
