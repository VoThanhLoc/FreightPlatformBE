using BuildingBlocks.Application.Results;

namespace Freight.Api.Authentication.BrowserSession;

/// <summary>Transport-level failures of browser mode. Messages are client-safe and never echo tokens or cookie values.</summary>
public static class BrowserSessionErrors
{
    public static readonly Error ClientModeInvalid = Error.Validation(
        "Auth.ClientModeInvalid", $"The {BrowserClient.HeaderName} header must be '{BrowserClient.HeaderValue}' or absent.");

    public static readonly Error OriginNotAllowed = Error.Forbidden(
        "Auth.BrowserOriginNotAllowed", "This request must come from the application's own origin.");

    public static readonly Error RefreshTokenInBody = Error.Validation(
        "Auth.RefreshTokenNotAllowedInBody", "In browser mode the refresh token is carried by the session cookie only; do not send it in the body.");

    /// <summary>Status 415 has no <see cref="ErrorType"/>; the filter writes it directly with this code and message.</summary>
    public const string ContentTypeInvalidCode = "Auth.BrowserContentTypeInvalid";

    public const string ContentTypeInvalidMessage = "Browser authentication requests must use Content-Type: application/json.";
}
