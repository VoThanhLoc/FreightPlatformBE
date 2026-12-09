namespace Identity.Application.Abstractions;

/// <summary>Claim names of Identity access tokens, shared by the token issuer and the API's token validation.</summary>
public static class AccessTokenClaims
{
    /// <summary>User id (registered claim <c>sub</c>).</summary>
    public const string Subject = "sub";

    /// <summary>Id of the <c>UserSession</c> the token was issued for.</summary>
    public const string SessionId = "sid";

    /// <summary>One claim per assigned global role code.</summary>
    public const string Role = "role";
}
