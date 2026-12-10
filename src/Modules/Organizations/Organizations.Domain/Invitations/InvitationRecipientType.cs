namespace Organizations.Domain.Invitations;

/// <summary>How the invited person is identified. Codes: <c>EMAIL</c>, <c>PHONE</c>.</summary>
public enum InvitationRecipientType
{
    Email = 1,
    Phone = 2,
}
