using BuildingBlocks.Application.Results;
using Identity.Application.Abstractions;
using Identity.Application.Common;

namespace Identity.Application.Users;

/// <summary>Returns an account with its global roles and permissions (used by "current user" and the admin user view).</summary>
public sealed class GetUserHandler(IUserRepository users)
{
    public async Task<Result<UserDto>> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<UserDto>(IdentityErrors.UserNotFound);
        }

        var roles = await users.GetRoleCodesAsync(userId, cancellationToken);
        var permissions = await users.GetPermissionCodesAsync(userId, cancellationToken);
        return Result.Success(UserDto.From(user, roles, permissions));
    }
}
