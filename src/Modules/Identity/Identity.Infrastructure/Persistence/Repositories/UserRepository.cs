using Identity.Application.Abstractions;
using Identity.Application.Common;
using Identity.Application.Users;
using Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(IdentityDbContext context) : IUserRepository
{
    private IQueryable<User> Aggregate => context.Users.Include(u => u.Profile).Include(u => u.Roles);

    public Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Aggregate.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public Task<User?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        Aggregate.SingleOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public Task<User?> GetByNormalizedPhoneNumberAsync(string normalizedPhoneNumber, CancellationToken cancellationToken) =>
        Aggregate.SingleOrDefaultAsync(u => u.NormalizedPhoneNumber == normalizedPhoneNumber, cancellationToken);

    public Task<UserLookupDto?> FindActiveForLookupAsync(AccountIdentifier identifier, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        var active = context.Users.AsNoTracking().Where(u => u.Status == UserStatus.Active);
        var matching = identifier switch
        {
            { Email: { } email } => active.Where(u => u.NormalizedEmail == email.Normalized),
            { PhoneNumber: { } phone } => active.Where(u => u.NormalizedPhoneNumber == phone.Normalized),
            _ => throw new ArgumentException("The identifier has neither an e-mail address nor a phone number.", nameof(identifier)),
        };
        return matching.Select(u => new UserLookupDto(u.Id, u.Profile.FullName)).SingleOrDefaultAsync(cancellationToken);
    }

    public Task<bool> IsEmailRegisteredAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        context.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public Task<bool> IsPhoneNumberRegisteredAsync(string normalizedPhoneNumber, CancellationToken cancellationToken) =>
        context.Users.AnyAsync(u => u.NormalizedPhoneNumber == normalizedPhoneNumber, cancellationToken);

    public async Task<IReadOnlyList<string>> GetRoleCodesAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from userRole in context.UserRoles
               join role in context.Roles on userRole.RoleId equals role.Id
               where userRole.UserId == userId
               orderby role.Code
               select role.Code).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> GetPermissionCodesAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from userRole in context.UserRoles
               join rolePermission in context.RolePermissions on userRole.RoleId equals rolePermission.RoleId
               join permission in context.Permissions on rolePermission.PermissionId equals permission.Id
               where userRole.UserId == userId
               select permission.Code).Distinct().OrderBy(code => code).ToListAsync(cancellationToken);

    public void Add(User user) => context.Users.Add(user);
}
