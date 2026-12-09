using Identity.Domain.Roles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Roles");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Code).HasMaxLength(Role.CodeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(r => r.Name).HasMaxLength(100).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(500).IsRequired();
        builder.HasIndex(r => r.Code).IsUnique();

        builder.HasMany(r => r.Permissions).WithOne().HasForeignKey(rp => rp.RoleId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(r => r.DomainEvents);

        builder.HasData(new
        {
            Id = IdentitySeedData.PlatformAdminRoleId,
            Code = SystemRoles.PlatformAdmin,
            Name = "Platform administrator",
            Description = "Platform-wide administrative access. Never granted by self-registration.",
            IsSystemRole = true,
            CreatedAt = IdentitySeedData.SeededAt,
            UpdatedAt = IdentitySeedData.SeededAt,
        });
    }
}

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("Permissions");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Code).HasMaxLength(Permission.CodeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(100).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(500).IsRequired();
        builder.Property(p => p.Module).HasMaxLength(50).IsUnicode(false).IsRequired();
        builder.HasIndex(p => p.Code).IsUnique();

        builder.HasData(new
        {
            Id = IdentitySeedData.UserReadPermissionId,
            Code = IdentityPermissions.UserRead,
            Name = "Read users",
            Description = "View any user's account details.",
            Module = "Identity",
            CreatedAt = IdentitySeedData.SeededAt,
        });
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("RolePermissions");
        builder.HasKey(rp => new { rp.RoleId, rp.PermissionId });
        builder.HasIndex(rp => rp.PermissionId);
        builder.HasOne<Permission>().WithMany().HasForeignKey(rp => rp.PermissionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasData(new
        {
            RoleId = IdentitySeedData.PlatformAdminRoleId,
            PermissionId = IdentitySeedData.UserReadPermissionId,
            AssignedAt = IdentitySeedData.SeededAt,
        });
    }
}
