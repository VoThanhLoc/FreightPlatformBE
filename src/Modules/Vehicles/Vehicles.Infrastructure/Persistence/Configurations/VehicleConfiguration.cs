using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Vehicles;
using static Vehicles.Infrastructure.Persistence.Configurations.EnumCodeConversion;

namespace Vehicles.Infrastructure.Persistence.Configurations;

internal sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public const int VehicleCodeMaxLength = 16;

    public void Configure(EntityTypeBuilder<Vehicle> builder)
    {
        builder.ToTable("Vehicles", table =>
        {
            table.HasCheckConstraint("CK_Vehicles_Weights", "[DesignGrossWeight] > 0 AND [PayloadCapacity] > 0 AND [PayloadCapacity] <= [DesignGrossWeight]");
            table.HasCheckConstraint("CK_Vehicles_Dimensions", "[Length] > 0 AND [Width] > 0 AND [Height] > 0 AND ([Volume] IS NULL OR [Volume] > 0)");
            table.HasCheckConstraint(
                "CK_Vehicles_Trailer",
                "([HasTrailer] = 1 AND [TrailerType] IS NOT NULL AND [TrailerGrossWeight] > 0) OR ([HasTrailer] = 0 AND [TrailerType] IS NULL AND [TrailerGrossWeight] IS NULL)");
        });
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();

        builder.Property(v => v.VehicleCode).HasMaxLength(VehicleCodeMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(v => v.VehicleCode).IsUnique();

        // One vehicle per plate among vehicles still in service; decommissioned records keep their plate as history.
        builder.Property(v => v.LicensePlate).HasMaxLength(LicensePlateFormat.MaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(v => v.LicensePlate)
            .IsUnique()
            .HasFilter($"[Status] <> {Sql(VehicleStatus.Decommissioned)}")
            .HasDatabaseName("UX_Vehicles_LicensePlate_InService");

        builder.HasOne<VehicleType>().WithMany().HasForeignKey(v => v.VehicleTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<VehicleBodyType>().WithMany().HasForeignKey(v => v.VehicleBodyTypeId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(v => v.Manufacturer).HasMaxLength(VehicleSpecification.TextMaxLength);
        builder.Property(v => v.Model).HasMaxLength(VehicleSpecification.TextMaxLength);
        builder.Property(v => v.Color).HasMaxLength(VehicleSpecification.ColorMaxLength);

        // Weights in kg (≤ 500 000, 2 decimals), dimensions in metres (≤ 50, 2 decimals), volume in m³: exact decimals.
        builder.Property(v => v.DesignGrossWeight).HasPrecision(12, 2);
        builder.Property(v => v.PayloadCapacity).HasPrecision(12, 2);
        builder.Property(v => v.TrailerGrossWeight).HasPrecision(12, 2);
        builder.Property(v => v.Length).HasPrecision(6, 2);
        builder.Property(v => v.Width).HasPrecision(6, 2);
        builder.Property(v => v.Height).HasPrecision(6, 2);
        builder.Property(v => v.Volume).HasPrecision(9, 2);

        builder.Property(v => v.TrailerType).HasOptionalEnumCode();
        builder.Property(v => v.TransmissionType).HasOptionalEnumCode();
        builder.Property(v => v.SpecialVehicleType).HasOptionalEnumCode();
        builder.Property(v => v.Status).HasEnumCode();
        builder.HasIndex(v => new { v.Status, v.VehicleTypeId });

        // Changed together with any ownership, agreement or inspection of the vehicle (see VehiclesUnitOfWork).
        builder.Property(v => v.RowVersion).IsRowVersion().IsRequired();

        builder.HasMany(v => v.Ownerships).WithOne().HasForeignKey(o => o.VehicleId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(v => v.Ownerships).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(v => v.OperatingAgreements).WithOne().HasForeignKey(a => a.VehicleId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(v => v.OperatingAgreements).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(v => v.Inspections).WithOne().HasForeignKey(i => i.VehicleId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(v => v.Inspections).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(v => v.VerifiedOwnership);
        builder.Ignore(v => v.PendingOwnershipClaim);
        builder.Ignore(v => v.ManagingParty);
        builder.Ignore(v => v.CurrentInspection);
        builder.Ignore(v => v.IsDecommissioned);
        builder.Ignore(v => v.DomainEvents);
    }
}
