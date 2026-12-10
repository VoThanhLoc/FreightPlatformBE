using System.Diagnostics.CodeAnalysis;
using Organizations.Domain.Common;

namespace Organizations.Domain.Invitations;

/// <summary>
/// The person an invitation is meant for: exactly one normalized e-mail address or E.164 phone number. The recipient may or
/// may not have an account yet; acceptance requires a signed-in account whose identifier is this one.
/// </summary>
public sealed record InvitationRecipient
{
    public const int IdentifierMaxLength = ContactIdentifiers.EmailMaxLength;

    private InvitationRecipient(InvitationRecipientType type, string identifier)
    {
        Type = type;
        Identifier = identifier;
    }

    public InvitationRecipientType Type { get; }

    /// <summary>Normalized identifier: lower-case e-mail or E.164 phone number.</summary>
    public string Identifier { get; }

    public static bool TryCreate(string? email, string? phoneNumber, [NotNullWhen(true)] out InvitationRecipient? recipient, [NotNullWhen(false)] out ValidationFailure? failure)
    {
        recipient = null;
        var hasEmail = !string.IsNullOrWhiteSpace(email);
        var hasPhone = !string.IsNullOrWhiteSpace(phoneNumber);
        if (hasEmail == hasPhone)
        {
            failure = new("Invitation.RecipientRequired", "Provide exactly one of an e-mail address or a phone number.");
            return false;
        }

        if (hasEmail)
        {
            var normalized = ContactIdentifiers.NormalizeEmail(email);
            if (normalized is null)
            {
                failure = new("Invitation.RecipientEmailInvalid", "The e-mail address is not valid.");
                return false;
            }

            recipient = new InvitationRecipient(InvitationRecipientType.Email, normalized);
        }
        else
        {
            var normalized = ContactIdentifiers.NormalizePhoneNumber(phoneNumber);
            if (normalized is null)
            {
                failure = new("Invitation.RecipientPhoneInvalid", "The phone number must be in international format, for example +84901234567.");
                return false;
            }

            recipient = new InvitationRecipient(InvitationRecipientType.Phone, normalized);
        }

        failure = null;
        return true;
    }

    /// <summary>Rehydrates a stored recipient (already normalized).</summary>
    public static InvitationRecipient FromStored(InvitationRecipientType type, string identifier) => new(type, identifier);

    /// <summary>
    /// Whether an account with the given normalized identifiers (as held by Identity) is this recipient. Ordinal comparison of
    /// normalized values: any difference means no match.
    /// </summary>
    public bool Matches(string? accountNormalizedEmail, string? accountNormalizedPhoneNumber) => Type switch
    {
        InvitationRecipientType.Email => accountNormalizedEmail is not null && string.Equals(Identifier, accountNormalizedEmail, StringComparison.Ordinal),
        InvitationRecipientType.Phone => accountNormalizedPhoneNumber is not null && string.Equals(Identifier, accountNormalizedPhoneNumber, StringComparison.Ordinal),
        _ => false,
    };
}
