using Identity.Domain.Sessions;
using Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("UserSessions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.DeviceName).HasMaxLength(DeviceInfo.DeviceNameMaxLength);
        builder.Property(s => s.DeviceId).HasMaxLength(DeviceInfo.DeviceIdMaxLength);
        builder.Property(s => s.IpAddress).HasMaxLength(RefreshToken.IpAddressMaxLength).IsUnicode(false);
        builder.Property(s => s.UserAgent).HasMaxLength(DeviceInfo.UserAgentMaxLength);
        builder.Property(s => s.RevocationReason).HasConversion<string>().HasMaxLength(32).IsUnicode(false);

        // Concurrency token: two requests changing the same session (e.g. rotating the same refresh token) cannot both commit.
        builder.Property(s => s.RowVersion).IsRowVersion();

        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.UserId, s.RevokedAt });

        builder.HasMany(s => s.RefreshTokens).WithOne().HasForeignKey(t => t.UserSessionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.RefreshTokens).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        // SHA-256 of the token; the raw token is never stored.
        builder.Property(t => t.TokenHash).HasMaxLength(RefreshToken.TokenHashLength).IsFixedLength().IsRequired();
        builder.HasIndex(t => t.TokenHash).IsUnique();

        builder.Property(t => t.RevocationReason).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.Property(t => t.CreatedByIp).HasMaxLength(RefreshToken.IpAddressMaxLength).IsUnicode(false);
        builder.Property(t => t.RevokedByIp).HasMaxLength(RefreshToken.IpAddressMaxLength).IsUnicode(false);

        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RefreshToken>().WithMany().HasForeignKey(t => t.ReplacedByTokenId).OnDelete(DeleteBehavior.NoAction);
    }
}
