using System.Security.Cryptography;
using System.Text;

namespace Drivers.Domain.Common;

/// <summary>
/// A versioned row that serializes decisions which read state outside one aggregate: assignment conflicts (per driver and
/// per vehicle) and licence-number ownership across drivers (per number). Every such use case reads its lock row
/// <b>before</b> reading the state it decides on, and touches it. Of two concurrent decisions on the same scope the second
/// commit fails on the row version (or, for the very first row, on the primary key) and writes nothing; and a decision that
/// reads the lock after the other one committed also sees that one's changes.
/// </summary>
public sealed class ConcurrencyLock
{
    // Also used by EF Core when materializing.
    private ConcurrencyLock(ConcurrencyLockScope scope, Guid scopeId, DateTimeOffset updatedAt)
    {
        Scope = scope;
        ScopeId = scopeId;
        UpdatedAt = updatedAt;
    }

    public ConcurrencyLockScope Scope { get; private set; }

    public Guid ScopeId { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static ConcurrencyLock Create(ConcurrencyLockScope scope, Guid scopeId, DateTimeOffset now) => new(scope, scopeId, now);

    /// <summary>
    /// The lock id of a normalized licence number: the first 16 bytes of its SHA-256 hash, so the number itself is not
    /// stored again. A hash collision would only serialize two unrelated numbers, never wrongly admit a duplicate.
    /// </summary>
    public static Guid LicenseNumberScopeId(string normalizedLicenseNumber)
    {
        ArgumentException.ThrowIfNullOrEmpty(normalizedLicenseNumber);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalizedLicenseNumber));
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>Marks the row changed so the commit checks (and bumps) its row version.</summary>
    public void Touch(DateTimeOffset now) => UpdatedAt = now > UpdatedAt ? now : UpdatedAt.AddTicks(1);
}
