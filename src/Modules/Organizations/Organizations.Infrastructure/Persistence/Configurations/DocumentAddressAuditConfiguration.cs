using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organizations.Domain.Addresses;
using Organizations.Domain.Audit;
using Organizations.Domain.Common;
using Organizations.Domain.Documents;
using Organizations.Domain.Organizations;

namespace Organizations.Infrastructure.Persistence.Configurations;

internal sealed class OrganizationDocumentConfiguration : IEntityTypeConfiguration<OrganizationDocument>
{
    public void Configure(EntityTypeBuilder<OrganizationDocument> builder)
    {
        builder.ToTable("OrganizationDocuments");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.HasOne<Organization>().WithMany().HasForeignKey(d => d.OrganizationId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(d => d.DocumentType).HasEnumCode();
        builder.Property(d => d.Status).HasEnumCode();
        builder.Property(d => d.FileStorageKey).HasMaxLength(OrganizationDocument.FileStorageKeyMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(d => d.FileStorageKey).IsUnique();
        builder.Property(d => d.OriginalFileName).HasMaxLength(DocumentFile.FileNameMaxLength).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(DocumentFile.ContentTypeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(d => d.RejectionReason).HasMaxLength(OrganizationDocument.RejectionReasonMaxLength);

        builder.HasIndex(d => new { d.OrganizationId, d.Status, d.CreatedAt });
        builder.Property<byte[]>(OrganizationConfiguration.RowVersion).IsRowVersion().IsRequired();
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class OrganizationAddressConfiguration : IEntityTypeConfiguration<OrganizationAddress>
{
    public void Configure(EntityTypeBuilder<OrganizationAddress> builder)
    {
        builder.ToTable("OrganizationAddresses");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasOne<Organization>().WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(a => a.AddressType).HasEnumCode();
        builder.Property(a => a.Label).HasMaxLength(AddressDetails.LabelMaxLength);
        builder.Property(a => a.AddressLine1).HasMaxLength(AddressDetails.LineMaxLength).IsRequired();
        builder.Property(a => a.AddressLine2).HasMaxLength(AddressDetails.LineMaxLength);
        builder.Property(a => a.Ward).HasMaxLength(AddressDetails.AreaMaxLength);
        builder.Property(a => a.District).HasMaxLength(AddressDetails.AreaMaxLength);
        builder.Property(a => a.City).HasMaxLength(AddressDetails.AreaMaxLength).IsRequired();
        builder.Property(a => a.PostalCode).HasMaxLength(AddressDetails.PostalCodeMaxLength).IsUnicode(false);
        builder.Property(a => a.CountryCode).HasMaxLength(2).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(a => a.ContactName).HasMaxLength(AddressDetails.ContactNameMaxLength);
        builder.Property(a => a.ContactPhone).HasMaxLength(ContactIdentifiers.PhoneNumberMaxLength).IsUnicode(false);
        builder.Property(a => a.Latitude).HasPrecision(9, AddressDetails.CoordinateScale);
        builder.Property(a => a.Longitude).HasPrecision(9, AddressDetails.CoordinateScale);

        // At most one REGISTERED (legal) address per organization; any number of other addresses.
        builder.HasIndex(a => a.OrganizationId)
            .IsUnique()
            .HasFilter($"[AddressType] = '{EnumCode.ToCode(AddressType.Registered)}'")
            .HasDatabaseName("UX_OrganizationAddresses_OrganizationId_Registered");
        builder.HasIndex(a => new { a.OrganizationId, a.AddressType });

        builder.Property<byte[]>(OrganizationConfiguration.RowVersion).IsRowVersion().IsRequired();
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class OrganizationAuditEntryConfiguration : IEntityTypeConfiguration<OrganizationAuditEntry>
{
    public void Configure(EntityTypeBuilder<OrganizationAuditEntry> builder)
    {
        // Append-only: the application only inserts audit rows.
        builder.ToTable("OrganizationAuditLog");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.Action).HasEnumCode();
        builder.Property(e => e.Details).HasMaxLength(OrganizationAuditEntry.DetailsMaxLength);
        builder.HasIndex(e => new { e.OrganizationId, e.OccurredAt });
    }
}
