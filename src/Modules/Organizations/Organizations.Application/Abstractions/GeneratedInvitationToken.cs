namespace Organizations.Application.Abstractions;

/// <summary>A new invitation token: the raw value (shown once, never stored or logged) and its SHA-256 hash (stored).</summary>
public sealed record GeneratedInvitationToken(string Value, byte[] Hash)
{
    /// <summary>Never print the token, for example in logs or exception messages.</summary>
    public override string ToString() => nameof(GeneratedInvitationToken);
}
