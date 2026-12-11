using BuildingBlocks.Domain;
using Drivers.Domain.Affiliations;
using Drivers.Domain.Common;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;

namespace Drivers.Domain.Drivers;

/// <summary>
/// A driver profile: exactly one per Identity account (<see cref="UserId"/>), created by the driver. Aggregate root of the
/// driver's licence records and organization affiliations. The name and contact details stay in Identity and are not
/// copied here; no national id number or date of birth is stored. Invariants:
/// <list type="bullet">
/// <item>Licence records are never deleted; a verified renewal supersedes the previous record of its class.</item>
/// <item>A licence (number, class, issue date) is recorded once per driver while it is on record.</item>
/// <item>At most one open affiliation per organization.</item>
/// <item>A suspended driver accepts no changes except reinstatement by a platform operator.</item>
/// </list>
/// Concurrency: the driver row is versioned on every change of the aggregate (including its child records).
/// </summary>
public sealed class Driver : AggregateRoot<Guid>
{
    public const string CodePrefix = "DRV-";
    public const int HomeBaseMaxLength = 100;
    public const int StatusReasonMaxLength = 500;
    public const int EarliestProfessionalYear = 1950;

    private readonly List<DriverLicense> _licenses = [];
    private readonly List<DriverAffiliation> _affiliations = [];

    // Also used by EF Core when materializing; the remaining properties are set from the database.
    private Driver(Guid id, Guid userId, string driverCode, DateTimeOffset createdAt)
        : base(id)
    {
        UserId = userId;
        DriverCode = driverCode;
        Status = DriverStatus.Active;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    /// <summary>The Identity account of the driver (unique; no foreign key across modules).</summary>
    public Guid UserId { get; private set; }

    /// <summary>Server-generated, unique, human-readable code, for example <c>DRV-3F9A0C12B7E4</c>.</summary>
    public string DriverCode { get; private set; }

    public DriverStatus Status { get; private set; }

    /// <summary>Reason of the current suspension.</summary>
    public string? StatusReason { get; private set; }

    /// <summary>Year the driver started driving professionally, if they say so.</summary>
    public int? ProfessionalSinceYear { get; private set; }

    /// <summary>Where the driver is usually based (province or city), to help dispatching.</summary>
    public string? HomeBase { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<DriverLicense> Licenses => _licenses.AsReadOnly();

    public IReadOnlyCollection<DriverAffiliation> Affiliations => _affiliations.AsReadOnly();

    public bool IsActive => Status == DriverStatus.Active;

    public static string CodeFor(Guid id) => CodePrefix + id.ToString("N")[^12..].ToUpperInvariant();

    public static Driver Register(Guid userId, int? professionalSinceYear, string? homeBase, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Driver.UserRequired", "A driver profile belongs to a user account.");
        }

        var id = Guid.CreateVersion7();
        var driver = new Driver(id, userId, CodeFor(id), now);
        driver.ApplyProfile(professionalSinceYear, homeBase, now);
        return driver;
    }

    public void UpdateProfile(int? professionalSinceYear, string? homeBase, DateTimeOffset now)
    {
        EnsureNotSuspended();
        ApplyProfile(professionalSinceYear, homeBase, now);
        UpdatedAt = now;
    }

    /// <summary>The driver stops driving for now (not assignable).</summary>
    public void Deactivate(DateTimeOffset now)
    {
        EnsureStatus(DriverStatus.Active, "Driver.NotActive", "Only an active driver can be deactivated.");
        Status = DriverStatus.Inactive;
        UpdatedAt = now;
    }

    public void Reactivate(DateTimeOffset now)
    {
        EnsureStatus(DriverStatus.Inactive, "Driver.NotInactive", "Only an inactive driver can be reactivated.");
        Status = DriverStatus.Active;
        UpdatedAt = now;
    }

    /// <summary>A platform operator suspends the driver (for example after a fraudulent licence record).</summary>
    public void Suspend(string? reason, DateTimeOffset now)
    {
        if (Status == DriverStatus.Suspended)
        {
            throw new DomainException("Driver.AlreadySuspended", "The driver is already suspended.");
        }

        StatusReason = Reason.Require(reason, StatusReasonMaxLength, "Driver.ReasonInvalid");
        Status = DriverStatus.Suspended;
        UpdatedAt = now;
    }

    public void Reinstate(DateTimeOffset now)
    {
        EnsureStatus(DriverStatus.Suspended, "Driver.NotSuspended", "Only a suspended driver can be reinstated.");
        StatusReason = null;
        Status = DriverStatus.Active;
        UpdatedAt = now;
    }

    /// <summary>Records a licence class the driver holds, as a draft to be submitted for verification.</summary>
    /// <param name="licenseNumber">Already normalized (<see cref="LicenseNumber.TryNormalize"/>).</param>
    public DriverLicense AddLicense(LicenseClass licenseClass, string licenseNumber, DateOnly issuedOn, DateOnly? expiresOn, string? issuingAuthority, Guid? documentId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(licenseClass);
        ArgumentException.ThrowIfNullOrWhiteSpace(licenseNumber);
        EnsureNotSuspended();
        if (!licenseClass.IsActive)
        {
            throw new DomainException("License.ClassInactive", "This licence class is no longer accepted for new licence records.");
        }

        var today = Text.UtcDate(now);
        if (issuedOn > today)
        {
            throw new DomainException("License.IssuedInFuture", "The issue date cannot be in the future.");
        }

        if (licenseClass.HasExpiry && expiresOn is null)
        {
            throw new DomainException("License.ExpiryRequired", "Licences of this class have an expiry date; it is required.");
        }

        if (!licenseClass.HasExpiry && expiresOn is not null)
        {
            throw new DomainException("License.ExpiryNotApplicable", "Licences of this class do not expire; leave the expiry date empty.");
        }

        if (expiresOn is { } expires && expires <= issuedOn)
        {
            throw new DomainException("License.DatesInvalid", "The expiry date must be after the issue date.");
        }

        if (expiresOn is { } lastDay && lastDay < today)
        {
            throw new DomainException("License.AlreadyExpired", "The licence has already expired.");
        }

        if (!Text.TryOptional(issuingAuthority, DriverLicense.IssuingAuthorityMaxLength, out var authority))
        {
            throw new DomainException("License.IssuingAuthorityInvalid", $"The issuing authority must be at most {DriverLicense.IssuingAuthorityMaxLength} characters.");
        }

        if (_licenses.Any(l => l.IsOnRecord && l.LicenseNumber == licenseNumber && l.LicenseClassId == licenseClass.Id && l.IssuedOn == issuedOn))
        {
            throw new DomainException("License.Duplicate", "This licence is already recorded.");
        }

        var license = DriverLicense.Create(Id, licenseNumber, licenseClass.Id, issuedOn, expiresOn, authority, documentId, now);
        _licenses.Add(license);
        UpdatedAt = now;
        return license;
    }

    public DriverLicense SubmitLicense(Guid licenseId, DateTimeOffset now)
    {
        EnsureNotSuspended();
        var license = FindLicense(licenseId);
        license.Submit(now);
        UpdatedAt = now;
        return license;
    }

    public DriverLicense WithdrawLicense(Guid licenseId, DateTimeOffset now)
    {
        EnsureNotSuspended();
        var license = FindLicense(licenseId);
        license.Withdraw(now);
        UpdatedAt = now;
        return license;
    }

    /// <summary>Verifies a pending licence; any other verified record of the same class is superseded (renewal).</summary>
    public DriverLicense VerifyLicense(Guid licenseId, Guid reviewerId, DateTimeOffset now)
    {
        var license = FindLicense(licenseId);
        license.Verify(reviewerId, now);
        foreach (var previous in _licenses.Where(l => l != license && l.IsVerified && l.LicenseClassId == license.LicenseClassId))
        {
            previous.Supersede(now);
        }

        UpdatedAt = now;
        return license;
    }

    public DriverLicense RejectLicense(Guid licenseId, Guid reviewerId, string? reason, DateTimeOffset now)
    {
        var license = FindLicense(licenseId);
        license.Reject(reviewerId, reason, now);
        UpdatedAt = now;
        return license;
    }

    /// <summary>Verified licences valid on <paramref name="today"/>.</summary>
    public IReadOnlyList<DriverLicense> ValidLicensesOn(DateOnly today) => _licenses.Where(l => l.IsValidOn(today)).ToList();

    public DriverLicense? FindLicenseOrNull(Guid licenseId) => _licenses.SingleOrDefault(l => l.Id == licenseId);

    /// <summary>Starts working for <paramref name="organizationId"/>.</summary>
    public DriverAffiliation Affiliate(Guid organizationId, AffiliationType type, DateOnly startDate, Guid actorUserId, DateTimeOffset now)
    {
        EnsureNotSuspended();
        if (organizationId == Guid.Empty)
        {
            throw new DomainException("Affiliation.OrganizationRequired", "The organization is required.");
        }

        if (OpenAffiliationWith(organizationId) is not null)
        {
            throw new DomainException("Affiliation.AlreadyExists", "The driver already has an open affiliation with this organization.");
        }

        var affiliation = DriverAffiliation.Create(Id, organizationId, type, startDate, actorUserId, now);
        _affiliations.Add(affiliation);
        UpdatedAt = now;
        return affiliation;
    }

    public DriverAffiliation SuspendAffiliation(Guid affiliationId, string? reason, Guid actorUserId, DateTimeOffset now)
    {
        var affiliation = FindAffiliation(affiliationId);
        affiliation.Suspend(reason, actorUserId, now);
        UpdatedAt = now;
        return affiliation;
    }

    public DriverAffiliation ReactivateAffiliation(Guid affiliationId, Guid actorUserId, DateTimeOffset now)
    {
        EnsureNotSuspended();
        var affiliation = FindAffiliation(affiliationId);
        affiliation.Reactivate(actorUserId, now);
        UpdatedAt = now;
        return affiliation;
    }

    /// <summary>Ends the affiliation (by the organization, or by the driver resigning). Always allowed, even when suspended.</summary>
    public DriverAffiliation TerminateAffiliation(Guid affiliationId, string? reason, Guid actorUserId, DateTimeOffset now)
    {
        var affiliation = FindAffiliation(affiliationId);
        affiliation.Terminate(reason, actorUserId, now);
        UpdatedAt = now;
        return affiliation;
    }

    /// <summary>The not-terminated affiliation with <paramref name="organizationId"/>, if any.</summary>
    public DriverAffiliation? OpenAffiliationWith(Guid organizationId) =>
        _affiliations.SingleOrDefault(a => a.OrganizationId == organizationId && a.IsOpen);

    public DriverAffiliation? FindAffiliationOrNull(Guid affiliationId) => _affiliations.SingleOrDefault(a => a.Id == affiliationId);

    private void ApplyProfile(int? professionalSinceYear, string? homeBase, DateTimeOffset now)
    {
        if (professionalSinceYear is { } year && (year < EarliestProfessionalYear || year > now.UtcDateTime.Year))
        {
            throw new DomainException("Driver.ProfessionalSinceInvalid", $"The year must be between {EarliestProfessionalYear} and the current year.");
        }

        if (!Text.TryOptional(homeBase, HomeBaseMaxLength, out var normalizedHomeBase))
        {
            throw new DomainException("Driver.HomeBaseInvalid", $"The home base must be at most {HomeBaseMaxLength} characters.");
        }

        ProfessionalSinceYear = professionalSinceYear;
        HomeBase = normalizedHomeBase;
    }

    private DriverLicense FindLicense(Guid licenseId) =>
        FindLicenseOrNull(licenseId) ?? throw new DomainException("License.NotFound", "The licence record was not found.");

    private DriverAffiliation FindAffiliation(Guid affiliationId) =>
        FindAffiliationOrNull(affiliationId) ?? throw new DomainException("Affiliation.NotFound", "The affiliation was not found.");

    private void EnsureNotSuspended()
    {
        if (Status == DriverStatus.Suspended)
        {
            throw new DomainException("Driver.Suspended", "The driver is suspended and cannot be changed.");
        }
    }

    private void EnsureStatus(DriverStatus expected, string code, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(code, message);
        }
    }
}
