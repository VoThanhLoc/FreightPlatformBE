using Identity.Application;
using Identity.Application.Authentication;
using Identity.Application.Users;
using Identity.Domain.Users;
using Identity.Infrastructure.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Identity.UnitTests.Support;

/// <summary>Wires the real Identity use cases to in-memory persistence, real BCrypt (minimum cost) and real refresh tokens.</summary>
internal sealed class IdentityTestHarness
{
    public const string Password = "Correct-horse-42";
    public const string Email = "Driver.One@Example.com";

    public FakeClock Clock { get; } = new();

    public InMemoryIdentityStore Store { get; } = new();

    public BCryptPasswordHasher Hasher { get; } = new(4);

    public RefreshTokenGenerator Tokens { get; } = new();

    public FakeAccessTokenIssuer AccessTokens { get; }

    public IdentityPolicyOptions Policy { get; } = new();

    public ClientContext Client { get; } = new("203.0.113.10", "UnitTest/1.0");

    public IdentityTestHarness() => AccessTokens = new FakeAccessTokenIssuer(Clock);

    public RegisterHandler Register() => new(Store, Store, Hasher, Clock);

    public LoginHandler Login() => new(Store, Store, Store, Hasher, Tokens, AccessTokens, Clock, Policy, NullLogger<LoginHandler>.Instance);

    public RefreshTokenHandler Refresh() => new(Store, Store, Store, Tokens, AccessTokens, Clock, Policy, NullLogger<RefreshTokenHandler>.Instance);

    public LogoutHandler Logout() => new(Store, Store, Tokens, Clock);

    public LogoutAllHandler LogoutAll() => new(Store, Store, Clock);

    public ChangePasswordHandler ChangePassword() => new(Store, Store, Store, Hasher, Clock, Policy);

    public GetUserHandler GetUser() => new(Store);

    public LookupUserHandler LookupUser() => new(Store);

    public UserPermissionService Permissions() => new(Store, Store, Clock);

    public async Task<User> RegisterUserAsync(string email = Email, string password = Password)
    {
        var result = await Register().HandleAsync(new RegisterCommand(email, null, password, password, "Driver One"), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return Store.Users.Single(u => u.Id == result.Value.Id);
    }

    public async Task<AuthTokensDto> LoginAsync(string identifier = Email, string password = Password)
    {
        var result = await Login().HandleAsync(new LoginCommand(identifier, password, "Pixel 9", null, Client), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return result.Value;
    }
}
