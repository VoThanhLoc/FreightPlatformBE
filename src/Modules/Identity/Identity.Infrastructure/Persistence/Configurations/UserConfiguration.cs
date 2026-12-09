using Identity.Domain.Roles;
using Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public const string UserRowVersion = "RowVersion";

    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users", table =>
            table.HasCheckConstraint("CK_Users_Identifier", "[NormalizedEmail] IS NOT NULL OR [NormalizedPhoneNumber] IS NOT NULL"));

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();

        builder.Property(u => u.Email).HasMaxLength(EmailAddress.MaxLength);
        builder.Property(u => u.NormalizedEmail).HasMaxLength(EmailAddress.MaxLength);
        builder.Property(u => u.PhoneNumber).HasMaxLength(PhoneNumber.MaxLength).IsUnicode(false);
        builder.Property(u => u.NormalizedPhoneNumber).HasMaxLength(PhoneNumber.MaxLength).IsUnicode(false);
        builder.Property(u => u.PasswordHash).HasMaxLength(100).IsUnicode(false).IsRequired();
        builder.Property(u => u.Status).HasConversion<string>().HasMaxLength(32).IsUnicode(false);

        // Concurrency token (shadow property, not part of the domain): concurrent updates of the same account, e.g. parallel
        // failed sign-ins, are detected and retried instead of silently overwriting each other.
        builder.Property<byte[]>(UserRowVersion).IsRowVersion().IsRequired();

        // Unique among accounts that have the identifier (filtered: many accounts may have no e-mail or no phone).
        builder.HasIndex(u => u.NormalizedEmail).IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");
        builder.HasIndex(u => u.NormalizedPhoneNumber).IsUnique().HasFilter("[NormalizedPhoneNumber] IS NOT NULL");

        builder.HasOne(u => u.Profile)
            .WithOne()
            .HasForeignKey<UserProfile>(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(u => u.Roles)
            .WithOne()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(u => u.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(u => u.DomainEvents);
    }
}

internal sealed class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> builder)
    {
        builder.ToTable("UserProfiles");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.FullName).HasMaxLength(UserProfile.FullNameMaxLength).IsRequired();
        builder.Property(p => p.AvatarUrl).HasMaxLength(UserProfile.AvatarUrlMaxLength);
        builder.HasIndex(p => p.UserId).IsUnique();
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("UserRoles");
        builder.HasKey(ur => new { ur.UserId, ur.RoleId });
        builder.HasIndex(ur => ur.RoleId);

        builder.HasOne<Role>().WithMany().HasForeignKey(ur => ur.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(ur => ur.AssignedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
