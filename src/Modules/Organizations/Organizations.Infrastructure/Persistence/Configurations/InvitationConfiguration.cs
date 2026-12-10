using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organizations.Domain.Common;
using Organizations.Domain.Invitations;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Infrastructure.Persistence.Configurations;

internal sealed class OrganizationInvitationConfiguration : IEntityTypeConfiguration<OrganizationInvitation>
{
    public void Configure(EntityTypeBuilder<OrganizationInvitation> builder)
    {
        builder.ToTable("OrganizationInvitations");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.HasOne<Organization>().WithMany().HasForeignKey(i => i.OrganizationId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(i => i.RecipientType).HasEnumCode();
        builder.Property(i => i.RecipientIdentifier).HasMaxLength(InvitationRecipient.IdentifierMaxLength).IsRequired();
        builder.Property(i => i.Status).HasEnumCode();

        // SHA-256 of the token; the raw token is never stored.
        builder.Property(i => i.TokenHash).HasMaxLength(OrganizationInvitation.TokenHashLength).IsFixedLength().IsRequired();
        builder.HasIndex(i => i.TokenHash).IsUnique();

        // One pending invitation per organization and recipient. A pending row past its expiry is marked EXPIRED before a
        // new invitation is created.
        builder.HasIndex(i => new { i.OrganizationId, i.RecipientType, i.RecipientIdentifier })
            .IsUnique()
            .HasFilter($"[Status] = '{EnumCode.ToCode(InvitationStatus.Pending)}'")
            .HasDatabaseName("UX_OrganizationInvitations_Recipient_Pending");
        builder.HasIndex(i => new { i.OrganizationId, i.Status, i.CreatedAt });

        // Accept/reject/revoke race: only one outcome can commit.
        builder.Property(i => i.RowVersion).IsRowVersion();

        builder.HasMany(i => i.Roles).WithOne().HasForeignKey(r => r.OrganizationInvitationId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(i => i.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(i => i.Recipient);
        builder.Ignore(i => i.DomainEvents);
    }
}

internal sealed class OrganizationInvitationRoleConfiguration : IEntityTypeConfiguration<OrganizationInvitationRole>
{
    public void Configure(EntityTypeBuilder<OrganizationInvitationRole> builder)
    {
        builder.ToTable("OrganizationInvitationRoles");
        builder.HasKey(r => new { r.OrganizationInvitationId, r.OrganizationRoleId });
        builder.HasOne<OrganizationRole>().WithMany().HasForeignKey(r => r.OrganizationRoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => r.OrganizationRoleId);
    }
}
