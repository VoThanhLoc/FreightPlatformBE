namespace Identity.Application.Users;

/// <summary>
/// The only facts a user lookup reveals: the account id (to reference the user as a party) and its display name (to
/// confirm the choice). Never the e-mail address, phone number, status, roles or any other account data.
/// </summary>
public sealed record UserLookupDto(Guid Id, string FullName);
