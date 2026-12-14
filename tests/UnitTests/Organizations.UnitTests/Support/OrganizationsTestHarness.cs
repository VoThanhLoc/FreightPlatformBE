using Identity.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Organizations.Application;
using Organizations.Application.Addresses;
using Organizations.Application.Common;
using Organizations.Application.Documents;
using Organizations.Application.Invitations;
using Organizations.Application.Members;
using Organizations.Application.Organizations;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;

namespace Organizations.UnitTests.Support;

/// <summary>Wires the real Organizations use cases to in-memory persistence and fake Identity/clock/current user.</summary>
internal sealed class OrganizationsTestHarness
{
    public FakeClock Clock { get; } = new();

    public FakeCurrentUser CurrentUser { get; } = new();

    public FakeUserDirectory Directory { get; } = new();

    public FakeInvitationTokenGenerator Tokens { get; } = new();

    public InMemoryOrganizationsStore Store { get; } = new();

    public OrganizationsOptions Options { get; } = new();

    private OrganizationAccessGuard Guard => new(Store, CurrentUser);

    public CreateOrganizationHandler CreateOrganization() => new(Store, Store, Store, CurrentUser, Clock, NullLogger<CreateOrganizationHandler>.Instance);

    public GetOrganizationHandler GetOrganization() => new(Guard, Store);

    public UpdateOrganizationHandler UpdateOrganization() => new(Store, Store, Store, CurrentUser, Clock);

    public ListMyOrganizationsHandler ListMyOrganizations() => new(Store, CurrentUser);

    public SearchOrganizationDirectoryHandler SearchDirectory() => new(Store);

    public ListOrganizationRolesHandler ListRoles() => new(Guard, Store);

    public ListMembersHandler ListMembers() => new(Guard, Store, Directory);

    public GetMemberHandler GetMember() => new(Guard, Store, Directory);

    public ChangeMemberStatusHandler ChangeMemberStatus() => new(Store, Store, Store, Directory, CurrentUser, Clock, NullLogger<ChangeMemberStatusHandler>.Instance);

    public MemberRolesHandler MemberRoles() => new(Store, Store, Store, Directory, CurrentUser, Clock, NullLogger<MemberRolesHandler>.Instance);

    public TransferOwnershipHandler TransferOwnership() => new(Store, Store, Store, Directory, CurrentUser, Clock, NullLogger<TransferOwnershipHandler>.Instance);

    public CreateInvitationHandler CreateInvitation() => new(Store, Store, Tokens, Store, Store, CurrentUser, Clock, Options, NullLogger<CreateInvitationHandler>.Instance);

    public ListInvitationsHandler ListInvitations() => new(Guard, Store, Store, Clock);

    public RevokeInvitationHandler RevokeInvitation() => new(Guard, Store, Store, Store, Store, Clock);

    public RespondToInvitationHandler RespondToInvitation() => new(Store, Store, Tokens, Directory, Store, Store, CurrentUser, Clock, NullLogger<RespondToInvitationHandler>.Instance);

    public RegisterDocumentHandler RegisterDocument() => new(Guard, Store, Store, Store, Clock);

    public ArchiveDocumentHandler ArchiveDocument() => new(Guard, Store, Store, Store, Clock);

    public DocumentQueriesHandler DocumentQueries() => new(Guard, Store);

    public ManageAddressHandler ManageAddress() => new(Guard, Store, Store, Store, Clock);

    public AddressQueriesHandler AddressQueries() => new(Guard, Store);

    /// <summary>Registers an Identity account (in the fake directory) and makes it the current user.</summary>
    public Guid SignInNewUser(string? email = null, string? phone = null, string fullName = "Test User", bool active = true)
    {
        var userId = Guid.CreateVersion7();
        Directory.Users[userId] = new UserIdentity(userId, email?.ToLowerInvariant() ?? $"user.{userId:N}@example.com", false, phone, false, active, fullName);
        CurrentUser.UserId = userId;
        return userId;
    }

    public void ActAs(Guid userId) => CurrentUser.UserId = userId;

    /// <summary>Creates an organization owned by a new signed-in user.</summary>
    public async Task<(Organization Organization, Guid OwnerUserId)> CreateOrganizationAsync(string code = "ACME-LOGISTICS")
    {
        var owner = SignInNewUser(fullName: "Owner One");
        var result = await CreateOrganization().HandleAsync(new CreateOrganizationCommand(code, "Acme Logistics", "TRANSPORT_COMPANY", null, null, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return (Store.Organizations.Single(o => o.Id == result.Value.Id), owner);
    }

    /// <summary>Adds a new user directly as an active member with <paramref name="roles"/> (bypassing invitations).</summary>
    public OrganizationMember AddMember(Organization organization, params string[] roles)
    {
        var userId = Guid.CreateVersion7();
        Directory.Users[userId] = new UserIdentity(userId, $"member.{userId:N}@example.com", false, null, false, true, $"Member {roles.FirstOrDefault()}");
        return organization.AddMember(userId, roles.Select(r => organization.FindRole(r)!.Id).ToList(), organization.CreatedByUserId, Clock.UtcNow);
    }
}
