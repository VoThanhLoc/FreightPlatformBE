using System.ComponentModel.DataAnnotations;

namespace Freight.Api.Controllers.Drivers;

// Transport-level validation (presence and size caps). Business validation (licence number format, class rules, dates,
// affiliation consent, assignment conflicts, authorization) is done by the Drivers use cases. The acting user always comes
// from the access token; verification fields (VerifiedAt, VerifiedByUserId) are never accepted from a client.

public sealed record DriverProfileRequest(int? ProfessionalSinceYear, [StringLength(100)] string? HomeBase);

public sealed record AddLicenseRequest(
    [Required, StringLength(20)] string? LicenseClass,
    [Required, StringLength(40)] string? LicenseNumber,
    [Required] DateOnly? IssuedOn,
    DateOnly? ExpiresOn,
    [StringLength(200)] string? IssuingAuthority,
    Guid? DocumentId);

public sealed record RegisterDriverDocumentRequest(
    [Required, StringLength(40)] string? DocumentType,
    [Required, StringLength(255)] string? OriginalFileName,
    [Required, StringLength(100)] string? ContentType,
    [Required] long? FileSize,
    DateOnly? IssuedAt,
    DateOnly? ExpiresAt);

/// <param name="DriverUserId">The member's user id, as listed by the organization's members.</param>
public sealed record CreateAffiliationRequest([Required] Guid? DriverUserId, [Required, StringLength(40)] string? AffiliationType, DateOnly? StartDate);

/// <param name="AssignAs"><c>USER</c> (the caller, assigning themself to their own or operated vehicle) or <c>ORGANIZATION</c>.</param>
/// <param name="OrganizationId">Required with <c>ORGANIZATION</c>: one of the caller's organizations.</param>
public sealed record CreateAssignmentRequest(
    [Required] Guid? DriverId,
    [Required] Guid? VehicleId,
    [Required, StringLength(40)] string? AssignAs,
    Guid? OrganizationId,
    [Required, StringLength(40)] string? AssignmentType,
    DateOnly? StartDate,
    DateOnly? EndDate);

/// <param name="OrganizationId">Check the driver for this organization (one of the caller's): affiliation and membership.</param>
/// <param name="VehicleId">Check the driver's licences against this vehicle (one the caller or their organization owns or operates).</param>
public sealed record DriverEligibilityCheckRequest(Guid? OrganizationId, Guid? VehicleId);

public sealed record DriverReasonRequest([StringLength(500)] string? Reason);
