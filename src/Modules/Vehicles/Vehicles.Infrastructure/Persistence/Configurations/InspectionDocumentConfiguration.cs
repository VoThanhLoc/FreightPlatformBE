using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Documents;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.Reminders;
using Vehicles.Domain.Vehicles;
using static Vehicles.Infrastructure.Persistence.Configurations.EnumCodeConversion;

namespace Vehicles.Infrastructure.Persistence.Configurations;

internal sealed class VehicleInspectionConfiguration : IEntityTypeConfiguration<VehicleInspection>
{
    public void Configure(EntityTypeBuilder<VehicleInspection> builder)
    {
        builder.ToTable("VehicleInspections", table =>
        {
            // Passed records carry their validity from the certificate; failed records grant none.
            table.HasCheckConstraint(
                "CK_VehicleInspections_Validity",
                $"([Status] = {Sql(InspectionStatus.Passed)} AND [ValidFrom] IS NOT NULL AND [ExpiresAt] > [ValidFrom]) OR " +
                $"([Status] = {Sql(InspectionStatus.Failed)} AND [ValidFrom] IS NULL AND [ExpiresAt] IS NULL)");
        });
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.InspectionNumber).HasMaxLength(InspectionDetails.NumberMaxLength).IsUnicode(false).IsRequired();
        builder.Property(i => i.InspectionCenter).HasMaxLength(InspectionDetails.CenterMaxLength);
        builder.Property(i => i.Status).HasEnumCode();
        builder.Property(i => i.VerificationStatus).HasEnumCode();
        builder.Property(i => i.RejectionReason).HasMaxLength(VehicleInspection.RejectionReasonMaxLength);
        builder.HasOne<VehicleDocument>().WithMany().HasForeignKey(i => i.DocumentId).OnDelete(DeleteBehavior.Restrict);

        // An inspection number is recorded once per vehicle, unless the earlier record was rejected.
        builder.HasIndex(i => new { i.VehicleId, i.InspectionNumber })
            .IsUnique()
            .HasFilter($"[VerificationStatus] <> {Sql(InspectionVerificationStatus.Rejected)}")
            .HasDatabaseName("UX_VehicleInspections_VehicleId_InspectionNumber");
        builder.HasIndex(i => new { i.VehicleId, i.VerificationStatus, i.InspectedAt });
        builder.HasIndex(i => new { i.VerificationStatus, i.SubmittedAt });

        builder.Ignore(i => i.IsApproved);
    }
}

internal sealed class VehicleDocumentConfiguration : IEntityTypeConfiguration<VehicleDocument>
{
    public void Configure(EntityTypeBuilder<VehicleDocument> builder)
    {
        builder.ToTable("VehicleDocuments", table =>
        {
            table.HasCheckConstraint("CK_VehicleDocuments_FileSize", "[FileSize] > 0");
            table.HasCheckConstraint("CK_VehicleDocuments_Dates", "[ExpiresAt] IS NULL OR [IssuedAt] IS NULL OR [ExpiresAt] >= [IssuedAt]");
        });
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(d => d.VehicleId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(d => d.DocumentType).HasEnumCode();
        builder.Property(d => d.Status).HasEnumCode();
        builder.Property(d => d.FileStorageKey).HasMaxLength(VehicleDocument.FileStorageKeyMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(d => d.FileStorageKey).IsUnique();
        builder.Property(d => d.OriginalFileName).HasMaxLength(DocumentFile.FileNameMaxLength).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(DocumentFile.ContentTypeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(d => d.RejectionReason).HasMaxLength(VehicleDocument.RejectionReasonMaxLength);
        builder.Property(d => d.RowVersion).IsRowVersion().IsRequired();
        builder.HasIndex(d => new { d.VehicleId, d.DocumentType, d.Status });
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class InspectionExpiryReminderConfiguration : IEntityTypeConfiguration<InspectionExpiryReminder>
{
    public void Configure(EntityTypeBuilder<InspectionExpiryReminder> builder)
    {
        builder.ToTable("InspectionExpiryReminders", table =>
            table.HasCheckConstraint("CK_InspectionExpiryReminders_Attempts", $"[AttemptCount] >= 0 AND [AttemptCount] <= {InspectionExpiryReminder.MaxAttempts}"));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(r => r.VehicleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<VehicleInspection>().WithMany().HasForeignKey(r => r.InspectionId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(r => r.ReminderType).HasEnumCode();
        builder.Property(r => r.Status).HasEnumCode();
        builder.Property(r => r.SuppressionReason).HasOptionalEnumCode();
        builder.Property(r => r.RowVersion).IsRowVersion().IsRequired();

        // Idempotency: one reminder of each type per inspection, ever.
        builder.HasIndex(r => new { r.InspectionId, r.ReminderType }).IsUnique();

        // Dispatcher scan: pending reminders by due time.
        builder.HasIndex(r => new { r.Status, r.DueAt }).HasFilter($"[Status] = {Sql(ReminderStatus.Pending)}");
        builder.HasIndex(r => new { r.VehicleId, r.Status });
    }
}

internal sealed class VehicleAuditEntryConfiguration : IEntityTypeConfiguration<VehicleAuditEntry>
{
    public void Configure(EntityTypeBuilder<VehicleAuditEntry> builder)
    {
        builder.ToTable("VehicleAuditEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Action).HasEnumCode();
        builder.Property(e => e.Details).HasMaxLength(VehicleAuditEntry.DetailsMaxLength);
        builder.HasIndex(e => new { e.VehicleId, e.OccurredAt });
        builder.HasIndex(e => new { e.ActorUserId, e.OccurredAt });
    }
}
