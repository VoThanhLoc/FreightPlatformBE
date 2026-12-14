using System.Security.Claims;
using BuildingBlocks.Application.Abstractions;
using Freight.Api.Authorization;
using Identity.Application.Abstractions;
using Identity.Application.Users;
using Identity.Domain.Sessions;
using Identity.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Options;

namespace Freight.Api.UnitTests;

public sealed class PermissionAuthorizationTests
{
    private static readonly Guid AdminId = Guid.NewGuid();

    [Fact]
    public async Task Permission_policy_is_built_on_demand_and_requires_an_authenticated_user()
    {
        var provider = new PermissionPolicyProvider(Options.Create(new AuthorizationOptions()));

        var policy = await provider.GetPolicyAsync("Permission:IDENTITY.USER.READ");

        Assert.NotNull(policy);
        Assert.Contains(policy.Requirements, r => r is DenyAnonymousAuthorizationRequirement);
        Assert.Equal("IDENTITY.USER.READ", Assert.Single(policy.Requirements.OfType<PermissionRequirement>()).Permission);
    }

    [Fact]
    public async Task Other_policy_names_are_delegated_to_the_default_provider()
    {
        var options = new AuthorizationOptions();
        options.AddPolicy("Named", p => p.RequireRole("X"));
        var provider = new PermissionPolicyProvider(Options.Create(options));

        Assert.NotNull(await provider.GetPolicyAsync("Named"));
        Assert.Null(await provider.GetPolicyAsync("Unknown"));
        Assert.Null(await provider.GetPolicyAsync("Permission:"));
    }

    [Fact]
    public void HasPermission_attribute_uses_the_permission_policy()
    {
        var attribute = new HasPermissionAttribute("IDENTITY.USER.READ");

        Assert.Equal("Permission:IDENTITY.USER.READ", attribute.Policy);
    }

    [Theory]
    [InlineData("IDENTITY.USER.READ", true)]
    [InlineData("IDENTITY.ROLE.MANAGE", false)]
    public async Task Handler_succeeds_only_when_the_user_holds_the_permission(string permission, bool expected)
    {
        var context = await AuthorizeAsync(Principal(AdminId), permission);

        Assert.Equal(expected, context.HasSucceeded);
    }

    [Fact]
    public async Task Handler_fails_for_another_user_and_for_a_principal_without_subject()
    {
        Assert.False((await AuthorizeAsync(Principal(Guid.NewGuid()), "IDENTITY.USER.READ")).HasSucceeded);
        Assert.False((await AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity("Bearer")), "IDENTITY.USER.READ")).HasSucceeded);
    }

    private static ClaimsPrincipal Principal(Guid userId) =>
        new(new ClaimsIdentity([new Claim(AccessTokenClaims.Subject, userId.ToString())], "Bearer"));

    private static async Task<AuthorizationHandlerContext> AuthorizeAsync(ClaimsPrincipal principal, string permission)
    {
        var requirement = new PermissionRequirement(permission);
        var context = new AuthorizationHandlerContext([requirement], principal, resource: null);
        var handler = new PermissionAuthorizationHandler(new UserPermissionService(new PermissionStub(), new SessionStub(), new FixedClock()));
        await handler.HandleAsync(context);
        return context;
    }

    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    /// <summary>Only <see cref="AdminId"/> holds IDENTITY.USER.READ.</summary>
    private sealed class PermissionStub : IUserRepository
    {
        public Task<IReadOnlyList<string>> GetPermissionCodesAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(userId == AdminId ? ["IDENTITY.USER.READ"] : []);

        public Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<User?> GetByNormalizedPhoneNumberAsync(string normalizedPhoneNumber, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<UserLookupDto?> FindActiveForLookupAsync(Identity.Application.Common.AccountIdentifier identifier, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsEmailRegisteredAsync(string normalizedEmail, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsPhoneNumberRegisteredAsync(string normalizedPhoneNumber, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetRoleCodesAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Add(User user) => throw new NotSupportedException();
    }

    private sealed class SessionStub : IUserSessionRepository
    {
        public Task<SessionForToken?> FindByRefreshTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<UserSession>> GetActiveByUserIdAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>?> GetActiveSessionRolesAsync(Guid sessionId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Add(UserSession session) => throw new NotSupportedException();
    }
}
