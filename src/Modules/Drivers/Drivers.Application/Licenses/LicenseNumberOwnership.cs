using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;
using Drivers.Application.Common;
using Drivers.Domain.Common;
using Drivers.Domain.Licenses;

namespace Drivers.Application.Licenses;

/// <summary>
/// A licence number belongs to one driver once a record of it is pending verification or verified. Drafts reserve nothing,
/// so nobody can block a number by typing it in.
/// <list type="bullet">
/// <item>Submitting is refused while another driver has the number pending or verified (<c>License.NumberInUse</c>).</item>
/// <item>Verifying is refused while another driver has the number verified (<c>License.NumberVerifiedForAnotherDriver</c>).
/// Another driver's pending record does not block it: the reviewer decides which claim is genuine and rejects the other.</item>
/// <item>A driver's own records never conflict with each other (several classes, renewals).</item>
/// </list>
/// Both checks run under the licence-number lock row, read before the check: of two concurrent submissions or
/// verifications of the same number by different drivers, one commits and the other gets 409 and writes nothing; a retry
/// then sees the committed record and gets the conflict above. No unique index can express the rule, because one driver
/// legitimately holds several records with the same number.
/// </summary>
internal static class LicenseNumberOwnership
{
    private static readonly LicenseStatus[] PendingOrVerified = [LicenseStatus.PendingVerification, LicenseStatus.Verified];

    private static readonly LicenseStatus[] Verified = [LicenseStatus.Verified];

    public static async Task<Error?> CheckBeforeSubmitAsync(
        IConcurrencyLockRepository locks, IDriverRepository drivers, DriverLicense license, DateTimeOffset now, CancellationToken cancellationToken) =>
        await HeldByAnotherAsync(locks, drivers, license, PendingOrVerified, now, cancellationToken) ? DriverErrors.LicenseNumberInUse : null;

    public static async Task<Error?> CheckBeforeVerifyAsync(
        IConcurrencyLockRepository locks, IDriverRepository drivers, DriverLicense license, DateTimeOffset now, CancellationToken cancellationToken) =>
        await HeldByAnotherAsync(locks, drivers, license, Verified, now, cancellationToken) ? DriverErrors.LicenseNumberVerifiedForAnotherDriver : null;

    private static async Task<bool> HeldByAnotherAsync(
        IConcurrencyLockRepository locks, IDriverRepository drivers, DriverLicense license, LicenseStatus[] statuses, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await ConcurrencyLocks.TouchAsync(locks, ConcurrencyLockScope.LicenseNumber, ConcurrencyLock.LicenseNumberScopeId(license.LicenseNumber), now, cancellationToken);
        return await drivers.LicenseNumberHeldByAnotherDriverAsync(license.LicenseNumber, license.DriverId, statuses, cancellationToken);
    }
}
