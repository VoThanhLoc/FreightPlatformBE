using BuildingBlocks.Domain;
using Identity.Domain.Users;

namespace Identity.UnitTests.Domain;

public sealed class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static User NewUser()
    {
        EmailAddress.TryCreate("user@example.com", out var email);
        return User.Register(email, null, "$2a$hash", "  Nguyen   Van  A ", Now);
    }

    [Fact]
    public void Registration_requires_an_identifier()
    {
        var exception = Assert.Throws<DomainException>(() => User.Register(null, null, "$2a$hash", "Name", Now));
        Assert.Equal("User.IdentifierRequired", exception.Code);
    }

    [Fact]
    public void New_user_is_active_unverified_without_roles_and_has_a_profile()
    {
        var user = NewUser();

        Assert.Equal(UserStatus.Active, user.Status);
        Assert.False(user.EmailVerified);
        Assert.False(user.PhoneVerified);
        Assert.Empty(user.Roles);
        Assert.Equal("user@example.com", user.NormalizedEmail);
        Assert.Equal(user.Id, user.Profile.UserId);
        Assert.Equal("Nguyen Van A", user.Profile.FullName);
        Assert.Equal(Now, user.CreatedAt);
    }

    [Fact]
    public void Reaching_the_failed_attempt_limit_locks_the_account_temporarily()
    {
        var user = NewUser();
        for (var i = 0; i < 4; i++)
        {
            user.RecordFailedLogin(Now, 5, TimeSpan.FromMinutes(15));
        }

        Assert.False(user.IsLockedOut(Now));
        user.RecordFailedLogin(Now, 5, TimeSpan.FromMinutes(15));

        Assert.True(user.IsLockedOut(Now));
        Assert.True(user.IsLockedOut(Now.AddMinutes(14)));
        Assert.False(user.IsLockedOut(Now.AddMinutes(15)));
        Assert.Equal(UserStatus.Active, user.Status); // lockout is not suspension
    }

    [Fact]
    public void Successful_login_resets_failures_and_records_the_time()
    {
        var user = NewUser();
        user.RecordFailedLogin(Now, 5, TimeSpan.FromMinutes(15));

        user.RecordSuccessfulLogin(Now.AddMinutes(1));

        Assert.Equal(0, user.FailedLoginAttempts);
        Assert.Null(user.LockoutEnd);
        Assert.Equal(Now.AddMinutes(1), user.LastLoginAt);
    }

    [Fact]
    public void Suspension_is_an_administrative_status_independent_of_lockout()
    {
        var user = NewUser();
        user.Suspend(Now);

        Assert.Equal(UserStatus.Suspended, user.Status);
        Assert.False(user.IsLockedOut(Now));

        user.Reactivate(Now);
        Assert.Equal(UserStatus.Active, user.Status);
    }

    [Fact]
    public void Assigning_a_role_is_idempotent()
    {
        var user = NewUser();
        var roleId = Guid.NewGuid();

        user.AssignRole(roleId, null, Now);
        user.AssignRole(roleId, null, Now);

        Assert.Single(user.Roles);
    }

    [Fact]
    public void Empty_full_name_is_rejected()
    {
        EmailAddress.TryCreate("user@example.com", out var email);
        Assert.Throws<DomainException>(() => User.Register(email, null, "$2a$hash", "   ", Now));
    }
}
