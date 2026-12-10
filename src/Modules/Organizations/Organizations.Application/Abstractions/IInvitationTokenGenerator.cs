namespace Organizations.Application.Abstractions;

public interface IInvitationTokenGenerator
{
    /// <summary>Generates a cryptographically random token.</summary>
    GeneratedInvitationToken Generate();

    /// <summary>Hashes a presented token for look-up. Returns null for values that cannot be a valid token.</summary>
    byte[]? ComputeHash(string? token);
}
