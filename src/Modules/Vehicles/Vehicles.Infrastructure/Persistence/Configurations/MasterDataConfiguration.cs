using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vehicles.Domain.MasterData;

namespace Vehicles.Infrastructure.Persistence.Configurations;

internal sealed class VehicleTypeConfiguration : IEntityTypeConfiguration<VehicleType>
{
    public void Configure(EntityTypeBuilder<VehicleType> builder)
    {
        builder.ToTable("VehicleTypes");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Code).HasMaxLength(VehicleType.CodeMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(t => t.Code).IsUnique();
        builder.Property(t => t.Name).HasMaxLength(VehicleType.NameMaxLength).IsRequired();

        builder.HasMany(t => t.CompatibleBodyTypes).WithOne().HasForeignKey(c => c.VehicleTypeId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.CompatibleBodyTypes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasData(MasterDataSeed.VehicleTypes);
    }
}

internal sealed class VehicleBodyTypeConfiguration : IEntityTypeConfiguration<VehicleBodyType>
{
    public void Configure(EntityTypeBuilder<VehicleBodyType> builder)
    {
        builder.ToTable("VehicleBodyTypes");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Code).HasMaxLength(VehicleBodyType.CodeMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(b => b.Code).IsUnique();
        builder.Property(b => b.Name).HasMaxLength(VehicleBodyType.NameMaxLength).IsRequired();
        builder.HasData(MasterDataSeed.BodyTypes);
    }
}

internal sealed class VehicleTypeBodyTypeConfiguration : IEntityTypeConfiguration<VehicleTypeBodyType>
{
    public void Configure(EntityTypeBuilder<VehicleTypeBodyType> builder)
    {
        builder.ToTable("VehicleTypeBodyTypes");
        builder.HasKey(c => new { c.VehicleTypeId, c.VehicleBodyTypeId });
        builder.HasOne<VehicleBodyType>().WithMany().HasForeignKey(c => c.VehicleBodyTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => c.VehicleBodyTypeId);
        builder.HasData(MasterDataSeed.Compatibility);
    }
}
