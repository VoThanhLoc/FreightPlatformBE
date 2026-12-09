using System.Text;
using Identity.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Security;

/// <summary>BCrypt (BCrypt.Net-Next) password hashing. The salt is generated per hash and embedded in it.</summary>
internal sealed class BCryptPasswordHasher : IPasswordHasher
{
    /// <summary>BCrypt only uses the first 72 bytes of its input.</summary>
    internal const int MaxInputBytes = 72;

    private readonly int _workFactor;
    private readonly Lazy<string> _dummyHash;

    public BCryptPasswordHasher(IOptions<PasswordHashingOptions> options)
        : this(options.Value.WorkFactor)
    {
    }

    internal BCryptPasswordHasher(int workFactor)
    {
        _workFactor = workFactor;

        // Same cost as real hashes, so verifying against it takes the same time.
        _dummyHash = new Lazy<string>(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"), _workFactor));
    }

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        if (Encoding.UTF8.GetByteCount(password) > MaxInputBytes)
        {
            // BCrypt ignores input beyond 72 bytes; the password policy rejects such passwords before hashing.
            throw new ArgumentException($"Passwords longer than {MaxInputBytes} UTF-8 bytes cannot be hashed with BCrypt.", nameof(password));
        }

        return BCrypt.Net.BCrypt.HashPassword(password, _workFactor);
    }

    public bool Verify(string password, string passwordHash)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentException.ThrowIfNullOrEmpty(passwordHash);

        if (Encoding.UTF8.GetByteCount(password) > MaxInputBytes)
        {
            // BCrypt would compare only the first 72 bytes, so "password + anything" could match. No stored password is that
            // long (policy), so this can never be correct; the dummy check keeps the timing of a real verification.
            VerifyDummy(string.Empty);
            return false;
        }

        try
        {
            return BCrypt.Net.BCrypt.Verify(password, passwordHash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            // A malformed stored hash never verifies.
            return false;
        }
    }

    public bool NeedsRehash(string passwordHash)
    {
        try
        {
            return BCrypt.Net.BCrypt.PasswordNeedsRehash(passwordHash, _workFactor);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return true;
        }
    }

    public void VerifyDummy(string password) => BCrypt.Net.BCrypt.Verify(password ?? string.Empty, _dummyHash.Value);
}
