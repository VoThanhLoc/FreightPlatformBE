using Drivers.Domain.Affiliations;
using Drivers.Domain.Drivers;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static Drivers.Infrastructure.Persistence.Configurations.EnumCodeConversion;

namespace Drivers.Infrastructure.Persistence.Configurations;

internal sealed class DriverConfiguration : IEntityTypeConfiguration<Driver>
{
    public const int DriverCodeMaxLength = 16;

    public void Configure(EntityTypeBuilder<Driver> builder)
    {
        builder.ToTable("Drivers", table =>
            table.HasCheckConstraint("CK_Drivers_ProfessionalSinceYear", $"[ProfessionalSinceYear] IS NULL OR [ProfessionalSinceYear] >= {Driver.EarliestProfessionalYear}"));
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();

        // One driver profile per Identity account (no FK: Identity owns its tables).
        builder.HasIndex(d => d.UserId).IsUnique();
        builder.Property(d => d.DriverCode).HasMaxLength(DriverCodeMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(d => d.DriverCode).IsUnique();
        builder.Property(d => d.Status).HasEnumCode();
        builder.Property(d => d.StatusReason).HasMaxLength(Driver.StatusReasonMaxLength);
        builder.Property(d => d.HomeBase).HasMaxLength(Driver.HomeBaseMaxLength);

        // Changed together with any licence record or affiliation of the driver (see DriversUnitOfWork).
        builder.Property(d => d.RowVersion).IsRowVersion().IsRequired();

        builder.HasMany(d => d.Licenses).WithOne().HasForeignKey(l => l.DriverId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(d => d.Licenses).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(d => d.Affiliations).WithOne().HasForeignKey(a => a.DriverId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(d => d.Affiliations).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(d => d.IsActive);
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class DriverLicenseConfiguration : IEntityTypeConfiguration<DriverLicense>
{
    public void Configure(EntityTypeBuilder<DriverLicense> builder)
    {
        builder.ToTable("DriverLicenses", table =>
            table.HasCheckConstraint("CK_DriverLicenses_Dates", "[ExpiresOn] IS NULL OR [ExpiresOn] > [IssuedOn]"));
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.LicenseNumber).HasMaxLength(LicenseNumber.MaxLength).IsUnicode(false).IsRequired();
        builder.HasOne<LicenseClass>().WithMany().HasForeignKey(l => l.LicenseClassId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Documents.DriverDocument>().WithMany().HasForeignKey(l => l.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(l => l.IssuingAuthority).HasMaxLength(DriverLicense.IssuingAuthorityMaxLength);
        builder.Property(l => l.Status).HasEnumCode();
        builder.Property(l => l.RejectionReason).HasMaxLength(DriverLicense.RejectionReasonMaxLength);

        var onRecord = $"[Status] IN ({Sql(LicenseStatus.Draft)}, {Sql(LicenseStatus.PendingVerification)}, {Sql(LicenseStatus.Verified)})";

        // A driver records the same licence (number, class, issue date) at most once. Scoped to the driver: drafts of other
        // drivers must not block anybody. Ownership of a number across drivers (pending or verified) cannot be a unique index,
        // because one driver legitimately holds several records with the same number (classes, renewals); it is enforced by
        // LicenseNumberOwnership under the licence-number lock row (ConcurrencyLocks).
        builder.HasIndex(l => new { l.DriverId, l.LicenseNumber, l.LicenseClassId, l.IssuedOn })
            .IsUnique()
            .HasFilter(onRecord)
            .HasDatabaseName("UX_DriverLicenses_Driver_Number_Class_IssuedOn_OnRecord");

        // "One verified record per class" is enforced by Driver.VerifyLicense under the driver's row version, not by a
        // filtered unique index: EF Core does not order the two updates of a renewal (new record verified, old one
        // superseded) within the statement batch, so such an index could reject a valid renewal.

        // "Number held by another driver" look-up and the verification queue.
        builder.HasIndex(l => new { l.LicenseNumber, l.Status });
        builder.HasIndex(l => new { l.Status, l.SubmittedAt });

        builder.Ignore(l => l.IsVerified);
        builder.Ignore(l => l.IsOnRecord);
        builder.Ignore(l => l.ExpiresAt);
    }
}

internal sealed class DriverAffiliationConfiguration : IEntityTypeConfiguration<DriverAffiliation>
{
    public void Configure(EntityTypeBuilder<DriverAffiliation> builder)
    {
        builder.ToTable("DriverAffiliations", table =>
            table.HasCheckConstraint("CK_DriverAffiliations_Period", "[EndDate] IS NULL OR [EndDate] >= [StartDate]"));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.AffiliationType).HasEnumCode();
        builder.Property(a => a.Status).HasEnumCode();
        builder.Property(a => a.StatusReason).HasMaxLength(DriverAffiliation.ReasonMaxLength);

        // One open (active or suspended) affiliation per driver and organization; terminated ones are history.
        builder.HasIndex(a => new { a.DriverId, a.OrganizationId })
            .IsUnique()
            .HasFilter($"[Status] <> {Sql(AffiliationStatus.Terminated)}")
            .HasDatabaseName("UX_DriverAffiliations_DriverId_OrganizationId_Open");

        // An organization's drivers.
        builder.HasIndex(a => new { a.OrganizationId, a.Status });

        builder.Ignore(a => a.IsOpen);
    }
}

internal sealed class LicenseClassConfiguration : IEntityTypeConfiguration<LicenseClass>
{
    public void Configure(EntityTypeBuilder<LicenseClass> builder)
    {
        builder.ToTable("LicenseClasses");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Code).HasMaxLength(LicenseClass.CodeMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(c => c.Code).IsUnique();
        builder.Property(c => c.Name).HasMaxLength(LicenseClass.NameMaxLength).IsRequired();
        builder.Property(c => c.Regime).HasEnumCode();
        builder.Property(c => c.MaxVehicleGrossWeight).HasPrecision(12, 2);
        builder.Property(c => c.MaxTrailerGrossWeight).HasPrecision(12, 2);

        // The initial classes with fixed ids (inserted by the migration). Their limits must be confirmed by the business;
        // changes are data changes made by later migrations.
        builder.HasData(LicenseClassCatalog.All.Select(c => new
        {
            c.Id,
            c.Code,
            c.Name,
            c.Regime,
            c.MaxVehicleGrossWeight,
            c.MaxTrailerGrossWeight,
            c.AllowsSemiTrailer,
            c.HasExpiry,
            c.IsActive,
            c.SortOrder,
        }));
    }
}
