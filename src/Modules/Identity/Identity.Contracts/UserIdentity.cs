namespace Identity.Contracts;

/// <summary>
/// Identity facts about one account, as other modules may see them.
/// </summary>
/// <param name="UserId">Account id (the <c>sub</c> of its access tokens).</param>
/// <param name="NormalizedEmail">Lower-case e-mail address, or null.</param>
/// <param name="EmailVerified">Whether the e-mail address was verified (no verification flow exists yet: always false).</param>
/// <param name="NormalizedPhoneNumber">E.164 phone number, or null.</param>
/// <param name="PhoneVerified">Whether the phone number was verified (no verification flow exists yet: always false).</param>
/// <param name="IsActive">False when the account is suspended.</param>
/// <param name="FullName">Display name.</param>
public sealed record UserIdentity(
    Guid UserId,
    string? NormalizedEmail,
    bool EmailVerified,
    string? NormalizedPhoneNumber,
    bool PhoneVerified,
    bool IsActive,
    string FullName);
