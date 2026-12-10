using BuildingBlocks.Domain;
using Organizations.Domain.Invitations;

namespace Organizations.UnitTests.Domain;

public sealed class InvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
    private static readonly Guid Inviter = Guid.CreateVersion7();

    internal static InvitationRecipient Email(string email = "Driver.One@Example.com")
    {
        Assert.True(InvitationRecipient.TryCreate(email, null, out var recipient, out var failure), failure?.Code);
        return recipient!;
    }

    private static OrganizationInvitation NewInvitation(params Guid[] roleIds) =>
        OrganizationInvitation.Create(Guid.CreateVersion7(), Email(), new byte[32], roleIds.Length == 0 ? [Guid.NewGuid()] : roleIds, Inviter, Now, Lifetime);

    [Fact]
    public void Created_invitation_is_pending_until_expiry()
    {
        var role = Guid.NewGuid();
        var invitation = NewInvitation(role, role);

        Assert.Equal(InvitationStatus.Pending, invitation.Status);
        Assert.Equal(Now + Lifetime, invitation.ExpiresAt);
        Assert.Equal(InvitationRecipientType.Email, invitation.RecipientType);
        Assert.Equal("driver.one@example.com", invitation.RecipientIdentifier);
        Assert.Equal(role, Assert.Single(invitation.Roles).OrganizationRoleId);
        Assert.Equal(InvitationStatus.Pending, invitation.StatusAt(Now + Lifetime - TimeSpan.FromSeconds(1)));
        Assert.Equal(InvitationStatus.Expired, invitation.StatusAt(Now + Lifetime));
    }

    [Fact]
    public void Accept_is_terminal_and_the_token_cannot_be_reused()
    {
        var invitation = NewInvitation();
        var user = Guid.CreateVersion7();

        invitation.Accept(user, Now.AddHours(1));

        Assert.Equal(InvitationStatus.Accepted, invitation.Status);
        Assert.Equal(user, invitation.RespondedByUserId);
        Assert.Equal(Now.AddHours(1), invitation.RespondedAt);
        Assert.Equal("Invitation.AlreadyAccepted", Assert.Throws<DomainException>(() => invitation.Accept(user, Now.AddHours(2))).Code);
        Assert.Equal("Invitation.AlreadyAccepted", Assert.Throws<DomainException>(() => invitation.Reject(user, Now.AddHours(2))).Code);
        Assert.Equal("Invitation.AlreadyAccepted", Assert.Throws<DomainException>(() => invitation.Revoke(Inviter, Now.AddHours(2))).Code);
    }

    [Fact]
    public void Reject_and_revoke_are_terminal()
    {
        var rejected = NewInvitation();
        rejected.Reject(Guid.NewGuid(), Now);
        Assert.Equal(InvitationStatus.Rejected, rejected.Status);
        Assert.Equal("Invitation.AlreadyRejected", Assert.Throws<DomainException>(() => rejected.Accept(Guid.NewGuid(), Now)).Code);

        var revoked = NewInvitation();
        revoked.Revoke(Inviter, Now);
        Assert.Equal(InvitationStatus.Revoked, revoked.Status);
        Assert.Equal(Inviter, revoked.RevokedByUserId);
        Assert.Equal("Invitation.Revoked", Assert.Throws<DomainException>(() => revoked.Accept(Guid.NewGuid(), Now)).Code);
    }

    [Fact]
    public void Expired_invitation_cannot_be_accepted_rejected_or_revoked()
    {
        var invitation = NewInvitation();
        var expired = Now + Lifetime;

        Assert.Equal("Invitation.Expired", Assert.Throws<DomainException>(() => invitation.Accept(Guid.NewGuid(), expired)).Code);
        Assert.Equal("Invitation.Expired", Assert.Throws<DomainException>(() => invitation.Reject(Guid.NewGuid(), expired)).Code);
        Assert.Equal("Invitation.Expired", Assert.Throws<DomainException>(() => invitation.Revoke(Inviter, expired)).Code);
        Assert.Equal(InvitationStatus.Pending, invitation.Status);
    }

    [Fact]
    public void Expiry_is_persisted_once()
    {
        var invitation = NewInvitation();

        Assert.False(invitation.MarkExpiredIfDue(Now));
        Assert.True(invitation.MarkExpiredIfDue(Now + Lifetime));
        Assert.Equal(InvitationStatus.Expired, invitation.Status);
        Assert.False(invitation.MarkExpiredIfDue(Now + Lifetime + Lifetime));
    }

    [Fact]
    public void Invalid_creation_is_rejected()
    {
        Assert.Equal("Invitation.TokenHashInvalid", Assert.Throws<DomainException>(() =>
            OrganizationInvitation.Create(Guid.NewGuid(), Email(), new byte[16], [Guid.NewGuid()], Inviter, Now, Lifetime)).Code);
        Assert.Equal("Invitation.RoleRequired", Assert.Throws<DomainException>(() =>
            OrganizationInvitation.Create(Guid.NewGuid(), Email(), new byte[32], [], Inviter, Now, Lifetime)).Code);
        Assert.Equal("Invitation.LifetimeInvalid", Assert.Throws<DomainException>(() =>
            OrganizationInvitation.Create(Guid.NewGuid(), Email(), new byte[32], [Guid.NewGuid()], Inviter, Now, TimeSpan.FromMinutes(5))).Code);
        Assert.Equal("Invitation.LifetimeInvalid", Assert.Throws<DomainException>(() =>
            OrganizationInvitation.Create(Guid.NewGuid(), Email(), new byte[32], [Guid.NewGuid()], Inviter, Now, TimeSpan.FromDays(31))).Code);
    }

    [Theory]
    [InlineData(null, null, "Invitation.RecipientRequired")]
    [InlineData("a@example.com", "+84901234567", "Invitation.RecipientRequired")]
    [InlineData("not-an-email", null, "Invitation.RecipientEmailInvalid")]
    [InlineData(null, "0901234567", "Invitation.RecipientPhoneInvalid")]
    public void Recipient_requires_exactly_one_valid_identifier(string? email, string? phone, string code)
    {
        Assert.False(InvitationRecipient.TryCreate(email, phone, out var recipient, out var failure));
        Assert.Null(recipient);
        Assert.Equal(code, failure!.Code);
    }

    [Fact]
    public void Recipient_matching_uses_normalized_identifiers_of_the_same_kind()
    {
        var email = Email(" Driver.One@Example.COM ");
        Assert.True(InvitationRecipient.TryCreate(null, "0084 901-234-567", out var phone, out _));

        Assert.True(email.Matches("driver.one@example.com", null));
        Assert.False(email.Matches("driver.two@example.com", "+84901234567"));
        Assert.False(email.Matches(null, "driver.one@example.com"));

        Assert.Equal("+84901234567", phone!.Identifier);
        Assert.True(phone.Matches(null, "+84901234567"));
        Assert.False(phone.Matches("+84901234567", null));
        Assert.False(phone.Matches(null, null));
    }
}
