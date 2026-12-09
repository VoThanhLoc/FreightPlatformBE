namespace Identity.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>Verifies <paramref name="password"/> against <paramref name="passwordHash"/> in constant time with respect to the password.</summary>
    bool Verify(string password, string passwordHash);

    /// <summary>True when the hash was produced with different parameters (e.g. a lower work factor) and should be re-hashed.</summary>
    bool NeedsRehash(string passwordHash);

    /// <summary>
    /// Performs a verification against a fixed dummy hash, so a sign-in for an unknown or locked account takes the same time
    /// as one for an existing account (prevents account enumeration by timing).
    /// </summary>
    void VerifyDummy(string password);
}
