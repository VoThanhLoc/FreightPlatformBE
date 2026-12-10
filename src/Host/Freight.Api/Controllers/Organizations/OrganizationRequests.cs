using System.ComponentModel.DataAnnotations;

namespace Freight.Api.Controllers.Organizations;

// Transport-level validation (presence and size caps). Business validation (formats, codes, roles, uniqueness) is done by
// the Organizations use cases, which return ProblemDetails with an errorCode. User ids are never accepted from the body:
// the acting user always comes from the access token.

public sealed record CreateOrganizationRequest(
    [Required, StringLength(64)] string? OrganizationCode,
    [Required, StringLength(200)] string? OrganizationName,
    [Required, StringLength(40)] string? OrganizationType,
    [StringLength(40)] string? TaxCode,
    [StringLength(254)] string? Email,
    [StringLength(32)] string? PhoneNumber);

public sealed record UpdateOrganizationRequest(
    [Required, StringLength(200)] string? OrganizationName,
    [Required, StringLength(40)] string? OrganizationType,
    [StringLength(40)] string? TaxCode,
    [StringLength(254)] string? Email,
    [StringLength(32)] string? PhoneNumber);

public sealed record TransferOwnershipRequest([Required] Guid? NewOwnerMemberId);

public sealed record CreateInvitationRequest(
    [StringLength(254)] string? Email,
    [StringLength(32)] string? PhoneNumber,
    [MaxLength(7)] IReadOnlyList<string>? Roles);

public sealed record InvitationTokenRequest([Required, StringLength(100)] string? Token);

public sealed record RegisterDocumentRequest(
    [Required, StringLength(40)] string? DocumentType,
    [Required, StringLength(255)] string? OriginalFileName,
    [Required, StringLength(100)] string? ContentType,
    [Required] long? FileSize);

public sealed record AddressRequest(
    [Required, StringLength(40)] string? AddressType,
    [StringLength(100)] string? Label,
    [Required, StringLength(200)] string? AddressLine1,
    [StringLength(200)] string? AddressLine2,
    [StringLength(100)] string? Ward,
    [StringLength(100)] string? District,
    [Required, StringLength(100)] string? City,
    [StringLength(20)] string? PostalCode,
    [Required, StringLength(2)] string? CountryCode,
    [StringLength(200)] string? ContactName,
    [StringLength(32)] string? ContactPhone,
    decimal? Latitude,
    decimal? Longitude);
