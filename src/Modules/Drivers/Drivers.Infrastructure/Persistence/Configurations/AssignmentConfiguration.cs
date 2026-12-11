using Drivers.Domain.Assignments;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static Drivers.Infrastructure.Persistence.Configurations.EnumCodeConversion;

namespace Drivers.Infrastructure.Persistence.Configurations;

internal sealed class DriverVehicleAssignmentConfiguration : IEntityTypeConfiguration<DriverVehicleAssignment>
{
    public void Configure(EntityTypeBuilder<DriverVehicleAssignment> builder)
    {
        builder.ToTable("DriverVehicleAssignments", table =>
        {
            table.HasCheckConstraint("CK_DriverVehicleAssignments_Period", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
            table.HasCheckConstraint(
                "CK_DriverVehicleAssignments_AssignedBy",
                $"[AssignedByPartyType] IN ({Sql(PartyType.User)}, {Sql(PartyType.Organization)})");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasOne<Driver>().WithMany().HasForeignKey(a => a.DriverId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(a => a.AssignedByPartyType).HasEnumCode();
        builder.Property(a => a.AssignmentType).HasEnumCode();
        builder.Property(a => a.Status).HasEnumCode();
        builder.Property(a => a.EndReason).HasMaxLength(DriverVehicleAssignment.EndReasonMaxLength);
        builder.Property(a => a.RowVersion).IsRowVersion().IsRequired();

        // Backstops of the conflict rules (checked in full under the assignment locks): at most one open-ended active
        // assignment per driver, and one open-ended active PRIMARY per vehicle.
        builder.HasIndex(a => a.DriverId, "UX_DriverVehicleAssignments_DriverId_OpenEnded")
            .IsUnique()
            .HasFilter($"[Status] = {Sql(AssignmentStatus.Active)} AND [EndDate] IS NULL");
        builder.HasIndex(a => a.VehicleId, "UX_DriverVehicleAssignments_VehicleId_Primary_OpenEnded")
            .IsUnique()
            .HasFilter($"[Status] = {Sql(AssignmentStatus.Active)} AND [AssignmentType] = {Sql(AssignmentType.Primary)} AND [EndDate] IS NULL");

        // Conflict checks and list filters.
        builder.HasIndex(a => new { a.DriverId, a.Status });
        builder.HasIndex(a => new { a.VehicleId, a.Status });
        builder.HasIndex(a => new { a.AssignedByPartyId, a.AssignedByPartyType, a.Status });

        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class ConcurrencyLockConfiguration : IEntityTypeConfiguration<ConcurrencyLock>
{
    public void Configure(EntityTypeBuilder<ConcurrencyLock> builder)
    {
        builder.ToTable("ConcurrencyLocks");
        builder.HasKey(l => new { l.Scope, l.ScopeId });
        builder.Property(l => l.Scope).HasEnumCode();
        builder.Property(l => l.RowVersion).IsRowVersion().IsRequired();
    }
}
