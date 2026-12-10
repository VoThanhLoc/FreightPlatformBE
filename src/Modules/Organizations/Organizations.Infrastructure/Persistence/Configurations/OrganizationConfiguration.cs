using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organizations.Domain.Common;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Infrastructure.Persistence.Configurations;

internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    /// <summary>Shadow concurrency token of the Organization aggregate (roles, members and member roles).</summary>
    public const string RowVersion = "RowVersion";

    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.ToTable("Organizations");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();

        builder.Property(o => o.OrganizationCode).HasMaxLength(Organization.CodeMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(o => o.OrganizationCode).IsUnique();

        builder.Property(o => o.OrganizationName).HasMaxLength(OrganizationDetails.NameMaxLength).IsRequired();
        builder.Property(o => o.OrganizationType).HasEnumCode();
        builder.Property(o => o.Status).HasEnumCode();

        // Indexed for look-up, deliberately not unique: tax codes are not verified yet, so uniqueness would let anyone
        // block a real company by registering its tax code first.
        builder.Property(o => o.TaxCode).HasMaxLength(OrganizationDetails.TaxCodeMaxLength).IsUnicode(false);
        builder.HasIndex(o => o.TaxCode).HasFilter("[TaxCode] IS NOT NULL");

        builder.Property(o => o.Email).HasMaxLength(ContactIdentifiers.EmailMaxLength);
        builder.Property(o => o.PhoneNumber).HasMaxLength(ContactIdentifiers.PhoneNumberMaxLength).IsUnicode(false);

        // Every change inside the aggregate updates this row (see OrganizationsUnitOfWork), so two concurrent membership
        // or role changes cannot both commit; this is what protects the "last OWNER" and transfer invariants.
        builder.Property<byte[]>(RowVersion).IsRowVersion().IsRequired();

        builder.HasMany(o => o.Roles).WithOne().HasForeignKey(r => r.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(o => o.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(o => o.Members).WithOne().HasForeignKey(m => m.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(o => o.Members).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(o => o.IsActive);
        builder.Ignore(o => o.DomainEvents);
    }
}

internal sealed class OrganizationRoleConfiguration : IEntityTypeConfiguration<OrganizationRole>
{
    public void Configure(EntityTypeBuilder<OrganizationRole> builder)
    {
        builder.ToTable("OrganizationRoles");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Code).HasMaxLength(OrganizationRole.CodeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(r => r.Name).HasMaxLength(OrganizationRole.NameMaxLength).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(OrganizationRole.DescriptionMaxLength).IsRequired();

        // Role codes and names are unique within an organization (not globally).
        builder.HasIndex(r => new { r.OrganizationId, r.Code }).IsUnique();
        builder.HasIndex(r => new { r.OrganizationId, r.Name }).IsUnique();
    }
}

internal sealed class OrganizationMemberConfiguration : IEntityTypeConfiguration<OrganizationMember>
{
    public void Configure(EntityTypeBuilder<OrganizationMember> builder)
    {
        builder.ToTable("OrganizationMembers");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Status).HasEnumCode();

        // UserId references identity.Users by value only: no cross-module foreign key.
        // At most one current (active or suspended) membership per user and organization; removed ones stay as history.
        builder.HasIndex(m => new { m.OrganizationId, m.UserId })
            .IsUnique()
            .HasFilter($"[Status] <> '{EnumCode.ToCode(OrganizationMemberStatus.Removed)}'")
            .HasDatabaseName("UX_OrganizationMembers_OrganizationId_UserId_Current");

        // "My organizations" look-up.
        builder.HasIndex(m => new { m.UserId, m.Status });
        builder.HasIndex(m => new { m.OrganizationId, m.Status, m.JoinedAt });

        builder.HasMany(m => m.Roles).WithOne().HasForeignKey(r => r.OrganizationMemberId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(m => m.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(m => m.IsActive);
    }
}

internal sealed class OrganizationMemberRoleConfiguration : IEntityTypeConfiguration<OrganizationMemberRole>
{
    public void Configure(EntityTypeBuilder<OrganizationMemberRole> builder)
    {
        builder.ToTable("OrganizationMemberRoles");
        builder.HasKey(r => new { r.OrganizationMemberId, r.OrganizationRoleId });
        builder.HasOne<OrganizationRole>().WithMany().HasForeignKey(r => r.OrganizationRoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => r.OrganizationRoleId);
    }
}
