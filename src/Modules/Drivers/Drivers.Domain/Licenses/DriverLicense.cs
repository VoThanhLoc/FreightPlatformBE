using BuildingBlocks.Domain;
using Drivers.Domain.Common;

namespace Drivers.Domain.Licenses;

/// <summary>
/// One licence class held by a driver, as printed on the licence, with its verification lifecycle (<see cref="LicenseStatus"/>).
/// Part of the <see cref="Drivers.Driver"/> aggregate. A renewal is recorded as a new record; verifying it supersedes the
/// previous record of the same class, so the history is kept. The licence number is personal data (see <see cref="LicenseNumber"/>).
/// </summary>
public sealed class DriverLicense : Entity<Guid>
{
    public const int IssuingAuthorityMaxLength = 200;
    public const int RejectionReasonMaxLength = 500;

    // Also used by EF Core when materializing.
    private DriverLicense(Guid id, Guid driverId, string licenseNumber, Guid licenseClassId, DateOnly issuedOn, DateOnly? expiresOn, string? issuingAuthority, Guid? documentId, DateTimeOffset createdAt)
        : base(id)
    {
        DriverId = driverId;
        LicenseNumber = licenseNumber;
        LicenseClassId = licenseClassId;
        IssuedOn = issuedOn;
        ExpiresOn = expiresOn;
        IssuingAuthority = issuingAuthority;
        DocumentId = documentId;
        Status = LicenseStatus.Draft;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid DriverId { get; private set; }

    /// <summary>Normalized licence number (personal data: never logged).</summary>
    public string LicenseNumber { get; private set; }

    public Guid LicenseClassId { get; private set; }

    public DateOnly IssuedOn { get; private set; }

    /// <summary>Last valid day (UTC calendar), or null for a class without expiry.</summary>
    public DateOnly? ExpiresOn { get; private set; }

    public string? IssuingAuthority { get; private set; }

    /// <summary>A <c>DRIVING_LICENSE</c> document of the same driver (metadata only until file storage exists).</summary>
    public Guid? DocumentId { get; private set; }

    public LicenseStatus Status { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public Guid? VerifiedByUserId { get; private set; }

    public string? RejectionReason { get; private set; }

    public DateTimeOffset? SupersededAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsVerified => Status == LicenseStatus.Verified;

    /// <summary>Whether the record still describes a licence the driver claims to hold (not rejected, withdrawn or superseded).</summary>
    public bool IsOnRecord => Status is LicenseStatus.Draft or LicenseStatus.PendingVerification or LicenseStatus.Verified;

    /// <summary>The instant the licence stops being valid: the end of <see cref="ExpiresOn"/> (UTC); null without expiry.</summary>
    public DateTimeOffset? ExpiresAt => ExpiresOn is { } expires ? new DateTimeOffset(expires.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;

    /// <summary>Verified, issued and not expired on <paramref name="today"/>: the only state that lets a driver drive.</summary>
    public bool IsValidOn(DateOnly today) => IsVerified && IssuedOn <= today && !IsExpiredOn(today);

    public bool IsExpiredOn(DateOnly today) => ExpiresOn is { } expires && today > expires;

    internal static DriverLicense Create(Guid driverId, string licenseNumber, Guid licenseClassId, DateOnly issuedOn, DateOnly? expiresOn, string? issuingAuthority, Guid? documentId, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), driverId, licenseNumber, licenseClassId, issuedOn, expiresOn, issuingAuthority, documentId, now);

    internal void Submit(DateTimeOffset now)
    {
        EnsureStatus(LicenseStatus.Draft, "License.NotDraft", "Only a draft licence record can be submitted for verification.");
        if (IsExpiredOn(Text.UtcDate(now)))
        {
            throw new DomainException("License.Expired", "An expired licence cannot be submitted for verification.");
        }

        Status = LicenseStatus.PendingVerification;
        SubmittedAt = now;
        UpdatedAt = now;
    }

    internal void Withdraw(DateTimeOffset now)
    {
        if (Status is not (LicenseStatus.Draft or LicenseStatus.PendingVerification))
        {
            throw new DomainException("License.CannotWithdraw", "Only a draft or pending licence record can be withdrawn.");
        }

        Status = LicenseStatus.Withdrawn;
        UpdatedAt = now;
    }

    internal void Verify(Guid reviewerId, DateTimeOffset now)
    {
        EnsureStatus(LicenseStatus.PendingVerification, "License.NotAwaitingVerification", "Only a licence pending verification can be verified.");
        if (IsExpiredOn(Text.UtcDate(now)))
        {
            throw new DomainException("License.Expired", "The licence has expired and cannot be verified; reject it instead.");
        }

        Status = LicenseStatus.Verified;
        VerifiedAt = now;
        VerifiedByUserId = reviewerId;
        UpdatedAt = now;
    }

    internal void Reject(Guid reviewerId, string? reason, DateTimeOffset now)
    {
        EnsureStatus(LicenseStatus.PendingVerification, "License.NotAwaitingVerification", "Only a licence pending verification can be rejected.");
        RejectionReason = Reason.Require(reason, RejectionReasonMaxLength, "License.RejectionReasonInvalid");
        Status = LicenseStatus.Rejected;
        VerifiedAt = now;
        VerifiedByUserId = reviewerId;
        UpdatedAt = now;
    }

    internal void Supersede(DateTimeOffset now)
    {
        EnsureStatus(LicenseStatus.Verified, "License.NotVerified", "Only a verified licence can be superseded.");
        Status = LicenseStatus.Superseded;
        SupersededAt = now;
        UpdatedAt = now;
    }

    private void EnsureStatus(LicenseStatus expected, string code, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(code, message);
        }
    }
}
