using Drivers.Domain.Audit;
using Drivers.Domain.Documents;
using Drivers.Domain.Drivers;
using Drivers.Domain.Licenses;
using Drivers.Domain.Reminders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static Drivers.Infrastructure.Persistence.Configurations.EnumCodeConversion;

namespace Drivers.Infrastructure.Persistence.Configurations;

internal sealed class DriverDocumentConfiguration : IEntityTypeConfiguration<DriverDocument>
{
    public void Configure(EntityTypeBuilder<DriverDocument> builder)
    {
        builder.ToTable("DriverDocuments", table =>
        {
            table.HasCheckConstraint("CK_DriverDocuments_FileSize", "[FileSize] > 0");
            table.HasCheckConstraint("CK_DriverDocuments_Dates", "[ExpiresAt] IS NULL OR [IssuedAt] IS NULL OR [ExpiresAt] >= [IssuedAt]");
        });
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.HasOne<Driver>().WithMany().HasForeignKey(d => d.DriverId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(d => d.DocumentType).HasEnumCode();
        builder.Property(d => d.Status).HasEnumCode();
        builder.Property(d => d.FileStorageKey).HasMaxLength(DriverDocument.FileStorageKeyMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(d => d.FileStorageKey).IsUnique();
        builder.Property(d => d.OriginalFileName).HasMaxLength(DocumentFile.FileNameMaxLength).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(DocumentFile.ContentTypeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(d => d.RowVersion).IsRowVersion().IsRequired();
        builder.HasIndex(d => new { d.DriverId, d.DocumentType, d.Status });
        builder.Ignore(d => d.CanSupportLicense);
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class LicenseExpiryReminderConfiguration : IEntityTypeConfiguration<LicenseExpiryReminder>
{
    public void Configure(EntityTypeBuilder<LicenseExpiryReminder> builder)
    {
        builder.ToTable("LicenseExpiryReminders", table =>
            table.HasCheckConstraint("CK_LicenseExpiryReminders_Attempts", $"[AttemptCount] >= 0 AND [AttemptCount] <= {LicenseExpiryReminder.MaxAttempts}"));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasOne<Driver>().WithMany().HasForeignKey(r => r.DriverId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DriverLicense>().WithMany().HasForeignKey(r => r.LicenseId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(r => r.ReminderType).HasEnumCode();
        builder.Property(r => r.Status).HasEnumCode();
        builder.Property(r => r.SuppressionReason).HasOptionalEnumCode();
        builder.Property(r => r.RowVersion).IsRowVersion().IsRequired();

        // Idempotency: one reminder of each type per licence record, ever.
        builder.HasIndex(r => new { r.LicenseId, r.ReminderType }).IsUnique();

        // Dispatcher scan: pending reminders by due time.
        builder.HasIndex(r => new { r.Status, r.DueAt }).HasFilter($"[Status] = {Sql(ReminderStatus.Pending)}");
        builder.HasIndex(r => new { r.DriverId, r.Status });
    }
}

internal sealed class DriverAuditEntryConfiguration : IEntityTypeConfiguration<DriverAuditEntry>
{
    public void Configure(EntityTypeBuilder<DriverAuditEntry> builder)
    {
        builder.ToTable("DriverAuditEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Action).HasEnumCode();
        builder.Property(e => e.Details).HasMaxLength(DriverAuditEntry.DetailsMaxLength);
        builder.HasIndex(e => new { e.DriverId, e.OccurredAt });
        builder.HasIndex(e => new { e.ActorUserId, e.OccurredAt });
    }
}
