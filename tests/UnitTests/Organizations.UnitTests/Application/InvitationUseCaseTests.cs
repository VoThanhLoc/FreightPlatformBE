using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Application.Invitations;
using Organizations.Domain.Audit;
using Organizations.Domain.Invitations;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;
using Organizations.UnitTests.Support;

namespace Organizations.UnitTests.Application;

public sealed class InvitationUseCaseTests
{
    private readonly OrganizationsTestHarness _harness = new();

    private async Task<(Organization Organization, Guid OwnerUserId, CreatedInvitationDto Created)> InviteAsync(string email = "Driver.One@Example.com", params string[] roles)
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync();
        var created = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, email, null, roles), CancellationToken.None);
        Assert.True(created.IsSuccess, created.Error?.Code);
        return (organization, ownerUserId, created.Value);
    }

    [Fact]
    public async Task Creating_an_invitation_stores_only_the_token_hash_and_reports_not_sent()
    {
        var (_, _, created) = await InviteAsync(roles: [OrganizationRoleCodes.Driver]);
        var stored = Assert.Single(_harness.Store.Invitations);

        Assert.Equal(43, created.Token.Length);
        Assert.Equal(CreatedInvitationDto.NotSent, created.Delivery);
        Assert.Equal("driver.one@example.com", created.Invitation.Recipient);
        Assert.Equal("EMAIL", created.Invitation.RecipientType);
        Assert.Equal([OrganizationRoleCodes.Driver], created.Invitation.Roles);
        Assert.Equal("PENDING", created.Invitation.Status);
        Assert.Equal(_harness.Clock.UtcNow + _harness.Options.InvitationLifetime, created.Invitation.ExpiresAt);
        Assert.Equal(_harness.Tokens.ComputeHash(created.Token), stored.TokenHash);
        Assert.DoesNotContain(created.Token, created.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(created.Token, string.Join('|', _harness.Store.AuditEntries.Select(e => e.Details)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_default_invited_role_is_member()
    {
        var (_, _, created) = await InviteAsync(roles: []);
        Assert.Equal([OrganizationRoleCodes.Member], created.Invitation.Roles);
    }

    [Fact]
    public async Task A_second_pending_invitation_for_the_same_recipient_is_rejected()
    {
        var (organization, _, _) = await InviteAsync("a@example.com");

        var duplicate = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, " A@EXAMPLE.com ", null, null), CancellationToken.None);

        Assert.Equal(OrganizationErrors.InvitationAlreadyPending, duplicate.Error);
        Assert.Single(_harness.Store.Invitations);
    }

    [Fact]
    public async Task A_concurrent_duplicate_invitation_is_mapped_to_conflict()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        _harness.Store.PlanSaveOutcome(SaveOutcome.UniqueConstraintViolation);

        var result = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, "race@example.com", null, null), CancellationToken.None);

        Assert.Equal(OrganizationErrors.InvitationAlreadyPending, result.Error);
    }

    [Fact]
    public async Task An_expired_pending_invitation_is_marked_expired_before_a_new_one_is_created()
    {
        var (organization, _, _) = await InviteAsync("a@example.com");
        _harness.Clock.Advance(_harness.Options.InvitationLifetime + TimeSpan.FromMinutes(1));

        var again = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, "a@example.com", null, null), CancellationToken.None);

        Assert.True(again.IsSuccess);
        Assert.Equal(InvitationStatus.Expired, _harness.Store.Invitations[0].Status);
        Assert.Equal(InvitationStatus.Pending, _harness.Store.Invitations[1].Status);
    }

    [Fact]
    public async Task A_manager_can_invite_only_with_roles_below_manager()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var manager = _harness.AddMember(organization, OrganizationRoleCodes.Manager);
        _harness.ActAs(manager.UserId);
        var handler = _harness.CreateInvitation();

        Assert.True((await handler.HandleAsync(new CreateInvitationCommand(organization.Id, "d@example.com", null, [OrganizationRoleCodes.Driver]), CancellationToken.None)).IsSuccess);
        Assert.Equal(OrganizationErrors.RoleNotGrantable, (await handler.HandleAsync(new CreateInvitationCommand(organization.Id, "m@example.com", null, [OrganizationRoleCodes.Manager]), CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.RoleNotGrantable, (await handler.HandleAsync(new CreateInvitationCommand(organization.Id, "o@example.com", null, [OrganizationRoleCodes.Owner]), CancellationToken.None)).Error);
    }

    [Fact]
    public async Task Members_without_invitation_manage_cannot_invite()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var dispatcher = _harness.AddMember(organization, OrganizationRoleCodes.Dispatcher);
        _harness.ActAs(dispatcher.UserId);

        var result = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, "x@example.com", null, null), CancellationToken.None);

        Assert.Equal(OrganizationErrors.Forbidden, result.Error);
        Assert.Empty(_harness.Store.Invitations);
    }

    [Theory]
    [InlineData(null, null, "Invitation.RecipientRequired")]
    [InlineData("a@example.com", "+84901234567", "Invitation.RecipientRequired")]
    [InlineData("not-an-email", null, "Invitation.RecipientEmailInvalid")]
    [InlineData(null, "0901", "Invitation.RecipientPhoneInvalid")]
    public async Task The_recipient_is_validated(string? email, string? phone, string expected)
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var result = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, email, phone, null), CancellationToken.None);
        Assert.Equal(expected, result.Error?.Code);
    }

    [Fact]
    public async Task The_recipient_accepts_and_gets_the_invited_roles_in_one_save()
    {
        var (organization, ownerUserId, created) = await InviteAsync("driver.one@example.com", OrganizationRoleCodes.Driver, OrganizationRoleCodes.Dispatcher);
        var recipient = _harness.SignInNewUser(email: "driver.one@example.com");
        var savesBefore = _harness.Store.SaveCount;

        var accepted = await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None);

        Assert.True(accepted.IsSuccess, accepted.Error?.Code);
        Assert.Equal(savesBefore + 1, _harness.Store.SaveCount);
        var member = organization.FindMembershipOf(recipient)!;
        Assert.Equal(accepted.Value.MemberId, member.Id);
        Assert.Equal([OrganizationRoleCodes.Dispatcher, OrganizationRoleCodes.Driver], organization.RoleCodesOf(member).Order(StringComparer.Ordinal));
        Assert.All(member.Roles, r => Assert.Equal(ownerUserId, r.AssignedByUserId));
        var invitation = _harness.Store.Invitations.Single();
        Assert.Equal(InvitationStatus.Accepted, invitation.Status);
        Assert.Equal(recipient, invitation.RespondedByUserId);
        Assert.Contains(_harness.Store.AuditEntries, e => e.Action == OrganizationAuditAction.MemberJoined && e.TargetUserId == recipient);
    }

    [Fact]
    public async Task A_phone_invitation_is_accepted_by_the_account_with_that_phone()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var created = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, null, "+84 901 234 567", null), CancellationToken.None);
        var recipient = _harness.SignInNewUser(phone: "+84901234567");

        var accepted = await _harness.RespondToInvitation().AcceptAsync(created.Value.Token, CancellationToken.None);

        Assert.True(accepted.IsSuccess, accepted.Error?.Code);
        Assert.NotNull(organization.FindMembershipOf(recipient));
    }

    [Fact]
    public async Task Someone_else_holding_the_token_cannot_accept_or_reject_it()
    {
        var (organization, _, created) = await InviteAsync("intended@example.com");
        var intruder = _harness.SignInNewUser(email: "intruder@example.com");
        var handler = _harness.RespondToInvitation();

        Assert.Equal(OrganizationErrors.InvitationRecipientMismatch, (await handler.AcceptAsync(created.Token, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.InvitationRecipientMismatch, (await handler.RejectAsync(created.Token, CancellationToken.None)).Error);
        Assert.Null(organization.FindMembershipOf(intruder));
        Assert.Equal(InvitationStatus.Pending, _harness.Store.Invitations.Single().Status);
    }

    [Fact]
    public async Task A_non_recipient_learns_nothing_about_a_used_or_revoked_token()
    {
        var (organization, ownerUserId, created) = await InviteAsync("owner.of.token@example.com");
        _harness.SignInNewUser(email: "owner.of.token@example.com");
        Assert.True((await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None)).IsSuccess);

        _harness.ActAs(ownerUserId);
        var secondInvite = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, "second@example.com", null, null), CancellationToken.None);
        Assert.True((await _harness.RevokeInvitation().HandleAsync(organization.Id, secondInvite.Value.Invitation.Id, CancellationToken.None)).IsSuccess);

        _harness.SignInNewUser(email: "intruder@example.com");
        Assert.Equal(OrganizationErrors.InvitationRecipientMismatch, (await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.InvitationRecipientMismatch, (await _harness.RespondToInvitation().RejectAsync(secondInvite.Value.Token, CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_suspended_member_cannot_reactivate_themselves_by_accepting_a_new_invitation()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var member = _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        organization.SuspendMember(member.Id, _harness.Clock.UtcNow);
        var email = _harness.Directory.Users[member.UserId].NormalizedEmail;
        _harness.ActAs(organization.CreatedByUserId);
        var invitation = await _harness.CreateInvitation().HandleAsync(new CreateInvitationCommand(organization.Id, email, null, [OrganizationRoleCodes.Manager]), CancellationToken.None);
        Assert.True(invitation.IsSuccess, invitation.Error?.Code);
        _harness.ActAs(member.UserId);

        var result = await _harness.RespondToInvitation().AcceptAsync(invitation.Value.Token, CancellationToken.None);

        Assert.Equal(OrganizationErrors.AlreadyMember, result.Error);
        Assert.False(member.IsActive);
        Assert.Equal([OrganizationRoleCodes.Driver], organization.RoleCodesOf(member));
    }

    [Fact]
    public async Task An_inactive_account_cannot_accept()
    {
        var (_, _, created) = await InviteAsync("intended@example.com");
        _harness.SignInNewUser(email: "intended@example.com", active: false);

        Assert.Equal(OrganizationErrors.AccountInactive, (await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_token_cannot_be_used_twice()
    {
        var (_, _, created) = await InviteAsync("once@example.com");
        _harness.SignInNewUser(email: "once@example.com");
        var handler = _harness.RespondToInvitation();

        Assert.True((await handler.AcceptAsync(created.Token, CancellationToken.None)).IsSuccess);
        Assert.Equal(OrganizationErrors.InvitationAlreadyAccepted, (await handler.AcceptAsync(created.Token, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.InvitationAlreadyAccepted, (await handler.RejectAsync(created.Token, CancellationToken.None)).Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Missing_malformed_or_unknown_tokens_are_rejected(string? token)
    {
        await InviteAsync();
        _harness.SignInNewUser(email: "driver.one@example.com");

        var result = await _harness.RespondToInvitation().AcceptAsync(token, CancellationToken.None);

        Assert.Contains(result.Error, new[] { OrganizationErrors.InvitationTokenRequired, OrganizationErrors.InvitationNotFound });
    }

    [Fact]
    public async Task An_expired_invitation_cannot_be_accepted_and_is_marked_expired()
    {
        var (_, _, created) = await InviteAsync("late@example.com");
        _harness.SignInNewUser(email: "late@example.com");
        _harness.Clock.Advance(_harness.Options.InvitationLifetime);

        var result = await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None);

        Assert.Equal(OrganizationErrors.InvitationExpired, result.Error);
        Assert.Equal(InvitationStatus.Expired, _harness.Store.Invitations.Single().Status);
    }

    [Fact]
    public async Task An_existing_member_cannot_accept_and_nothing_changes()
    {
        var (organization, ownerUserId, created) = await InviteAsync("owner@example.com");
        _harness.Directory.Users[ownerUserId] = _harness.Directory.Users[ownerUserId] with { NormalizedEmail = "owner@example.com" };
        _harness.ActAs(ownerUserId);

        var result = await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None);

        Assert.Equal(OrganizationErrors.AlreadyMember, result.Error);
        Assert.Single(organization.Members);
        Assert.Equal(InvitationStatus.Pending, _harness.Store.Invitations.Single().Status);
    }

    [Fact]
    public async Task Acceptance_into_a_suspended_organization_is_rejected()
    {
        var (organization, _, created) = await InviteAsync("x@example.com");
        organization.Suspend(_harness.Clock.UtcNow);
        _harness.SignInNewUser(email: "x@example.com");

        Assert.Equal(OrganizationErrors.NotActive, (await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_concurrent_acceptance_is_reported_as_a_conflict()
    {
        var (_, _, created) = await InviteAsync("race@example.com");
        _harness.SignInNewUser(email: "race@example.com");
        _harness.Store.PlanSaveOutcome(SaveOutcome.ConcurrencyConflict);

        var result = await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None);

        Assert.Equal(OrganizationErrors.ConcurrentModification, result.Error);
    }

    [Fact]
    public async Task The_recipient_can_reject()
    {
        var (organization, _, created) = await InviteAsync("no@example.com");
        var recipient = _harness.SignInNewUser(email: "no@example.com");

        Assert.True((await _harness.RespondToInvitation().RejectAsync(created.Token, CancellationToken.None)).IsSuccess);
        Assert.Equal(InvitationStatus.Rejected, _harness.Store.Invitations.Single().Status);
        Assert.Null(organization.FindMembershipOf(recipient));
    }

    [Fact]
    public async Task A_revoked_invitation_cannot_be_accepted()
    {
        var (organization, ownerUserId, created) = await InviteAsync("revoked@example.com");
        _harness.ActAs(ownerUserId);
        var revoked = await _harness.RevokeInvitation().HandleAsync(organization.Id, created.Invitation.Id, CancellationToken.None);
        Assert.Equal("REVOKED", revoked.Value.Status);

        _harness.SignInNewUser(email: "revoked@example.com");
        Assert.Equal(OrganizationErrors.InvitationRevoked, (await _harness.RespondToInvitation().AcceptAsync(created.Token, CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_manager_cannot_revoke_an_invitation_with_roles_above_their_grant()
    {
        var (organization, _, created) = await InviteAsync("admin.to.be@example.com", OrganizationRoleCodes.Manager);
        var manager = _harness.AddMember(organization, OrganizationRoleCodes.Manager);
        _harness.ActAs(manager.UserId);

        var result = await _harness.RevokeInvitation().HandleAsync(organization.Id, created.Invitation.Id, CancellationToken.None);

        Assert.Equal(OrganizationErrors.RoleNotGrantable, result.Error);
    }

    [Fact]
    public async Task An_invitation_of_another_organization_cannot_be_revoked_or_listed()
    {
        var (first, _, created) = await InviteAsync();
        var (second, secondOwner) = await _harness.CreateOrganizationAsync("SECOND");
        _harness.ActAs(secondOwner);

        Assert.Equal(OrganizationErrors.InvitationNotFound, (await _harness.RevokeInvitation().HandleAsync(second.Id, created.Invitation.Id, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.NotFound, (await _harness.ListInvitations().HandleAsync(first.Id, null, null, null, CancellationToken.None)).Error);
        Assert.Equal(0, (await _harness.ListInvitations().HandleAsync(second.Id, null, null, null, CancellationToken.None)).Value.TotalCount);
    }

    [Fact]
    public async Task Listing_reports_expiry_and_filters_by_status()
    {
        var (organization, ownerUserId, _) = await InviteAsync("a@example.com");
        _harness.Clock.Advance(_harness.Options.InvitationLifetime + TimeSpan.FromHours(1));
        _harness.ActAs(ownerUserId);

        var expired = await _harness.ListInvitations().HandleAsync(organization.Id, "expired", null, null, CancellationToken.None);
        var pending = await _harness.ListInvitations().HandleAsync(organization.Id, "PENDING", null, null, CancellationToken.None);

        Assert.Equal("EXPIRED", Assert.Single(expired.Value.Items).Status);
        Assert.Empty(pending.Value.Items);
    }
}
