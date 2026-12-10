using System.Diagnostics.CodeAnalysis;
using Vehicles.Domain.Common;

namespace Vehicles.Domain.Inspections;

/// <summary>
/// The validated content of an inspection record. All instants are UTC. The validity period comes from the inspection
/// certificate itself; no legal inspection interval is assumed.
/// </summary>
public sealed record InspectionDetails
{
    public const int NumberMaxLength = 50;
    public const int CenterMaxLength = 200;

    private InspectionDetails(string inspectionNumber, string? inspectionCenter, DateTimeOffset inspectedAt, InspectionStatus status, DateTimeOffset? validFrom, DateTimeOffset? expiresAt)
    {
        InspectionNumber = inspectionNumber;
        InspectionCenter = inspectionCenter;
        InspectedAt = inspectedAt;
        Status = status;
        ValidFrom = validFrom;
        ExpiresAt = expiresAt;
    }

    /// <summary>The certificate or report number, upper-case, without surrounding whitespace.</summary>
    public string InspectionNumber { get; }

    public string? InspectionCenter { get; }

    public DateTimeOffset InspectedAt { get; }

    public InspectionStatus Status { get; }

    /// <summary>Start of validity (passed inspections only); not before the UTC day of the inspection.</summary>
    public DateTimeOffset? ValidFrom { get; }

    /// <summary>End of validity, exclusive (passed inspections only); after <see cref="ValidFrom"/>.</summary>
    public DateTimeOffset? ExpiresAt { get; }

    public static bool TryCreate(
        string? inspectionNumber,
        string? inspectionCenter,
        DateTimeOffset inspectedAt,
        InspectionStatus status,
        DateTimeOffset? validFrom,
        DateTimeOffset? expiresAt,
        DateTimeOffset now,
        [NotNullWhen(true)] out InspectionDetails? details,
        [NotNullWhen(false)] out ValidationFailure? failure)
    {
        details = null;
        var number = Text.CollapseWhitespace(inspectionNumber)?.ToUpperInvariant();
        if (number is null || number.Length > NumberMaxLength || number.Any(char.IsControl))
        {
            failure = new("Inspection.NumberInvalid", $"The inspection number is required and can have at most {NumberMaxLength} characters.");
            return false;
        }

        if (!Text.TryOptional(inspectionCenter, CenterMaxLength, out var center))
        {
            failure = new("Inspection.CenterInvalid", $"The inspection centre can have at most {CenterMaxLength} characters.");
            return false;
        }

        if (!Enum.IsDefined(status))
        {
            failure = new("Inspection.StatusInvalid", "The inspection status must be PASSED or FAILED.");
            return false;
        }

        var inspected = inspectedAt.ToUniversalTime();
        if (inspected > now)
        {
            failure = new("Inspection.InspectedInFuture", "The inspection date cannot be in the future.");
            return false;
        }

        if (status == InspectionStatus.Failed)
        {
            if (validFrom is not null || expiresAt is not null)
            {
                failure = new("Inspection.ValidityNotAllowed", "A failed inspection has no validity period.");
                return false;
            }

            details = new InspectionDetails(number, center, inspected, status, null, null);
            failure = null;
            return true;
        }

        if (validFrom is not { } from || expiresAt is not { } expires)
        {
            failure = new("Inspection.ValidityRequired", "A passed inspection needs its validity start and expiry, as stated on the certificate.");
            return false;
        }

        var validFromUtc = from.ToUniversalTime();
        var expiresUtc = expires.ToUniversalTime();
        if (validFromUtc < new DateTimeOffset(inspected.UtcDateTime.Date, TimeSpan.Zero))
        {
            failure = new("Inspection.ValidFromBeforeInspection", "The validity cannot start before the day of the inspection.");
            return false;
        }

        if (expiresUtc <= validFromUtc)
        {
            failure = new("Inspection.ExpiryInvalid", "The expiry must be after the start of validity.");
            return false;
        }

        details = new InspectionDetails(number, center, inspected, status, validFromUtc, expiresUtc);
        failure = null;
        return true;
    }
}
