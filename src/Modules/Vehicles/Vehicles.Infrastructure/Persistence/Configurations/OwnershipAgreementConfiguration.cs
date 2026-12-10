using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Documents;
using Vehicles.Domain.Ownerships;
using static Vehicles.Infrastructure.Persistence.Configurations.EnumCodeConversion;

namespace Vehicles.Infrastructure.Persistence.Configurations;

internal static class PartyColumns
{
    /// <summary>Exactly one of the two id columns is set, and it matches the party type.</summary>
    public static string Constraint(string prefix) =>
        $"([{prefix}Type] = {Sql(PartyType.User)} AND [{prefix}UserId] IS NOT NULL AND [{prefix}OrganizationId] IS NULL) OR " +
        $"([{prefix}Type] = {Sql(PartyType.Organization)} AND [{prefix}OrganizationId] IS NOT NULL AND [{prefix}UserId] IS NULL)";
}

internal sealed class VehicleOwnershipConfiguration : IEntityTypeConfiguration<VehicleOwnership>
{
    public void Configure(EntityTypeBuilder<VehicleOwnership> builder)
    {
        builder.ToTable("VehicleOwnerships", table =>
        {
            table.HasCheckConstraint("CK_VehicleOwnerships_Owner", PartyColumns.Constraint("Owner"));
            table.HasCheckConstraint("CK_VehicleOwnerships_Period", "[OwnershipEndDate] IS NULL OR [OwnershipEndDate] >= [OwnershipStartDate]");
        });
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.OwnerType).HasEnumCode();
        builder.Property(o => o.ClaimType).HasEnumCode();
        builder.Property(o => o.Status).HasEnumCode();
        builder.Property(o => o.RejectionReason).HasMaxLength(VehicleOwnership.RejectionReasonMaxLength);
        builder.HasOne<VehicleDocument>().WithMany().HasForeignKey(o => o.SupportingDocumentId).OnDelete(DeleteBehavior.Restrict);

        // At most one open claim and one verified (current) owner per vehicle; everything else is history.
        builder.HasIndex(o => o.VehicleId, "UX_VehicleOwnerships_VehicleId_Pending")
            .IsUnique()
            .HasFilter($"[Status] = {Sql(OwnershipStatus.PendingVerification)}");
        builder.HasIndex(o => o.VehicleId, "UX_VehicleOwnerships_VehicleId_Verified")
            .IsUnique()
            .HasFilter($"[Status] = {Sql(OwnershipStatus.Verified)}");

        // Owner look-ups (vehicles I manage) and the verification queue.
        builder.HasIndex(o => new { o.OwnerUserId, o.Status }).HasFilter("[OwnerUserId] IS NOT NULL");
        builder.HasIndex(o => new { o.OwnerOrganizationId, o.Status }).HasFilter("[OwnerOrganizationId] IS NOT NULL");
        builder.HasIndex(o => new { o.Status, o.CreatedAt });

        builder.Ignore(o => o.Owner);
    }
}

internal sealed class VehicleOperatingAgreementConfiguration : IEntityTypeConfiguration<VehicleOperatingAgreement>
{
    public void Configure(EntityTypeBuilder<VehicleOperatingAgreement> builder)
    {
        builder.ToTable("VehicleOperatingAgreements", table =>
        {
            table.HasCheckConstraint("CK_VehicleOperatingAgreements_Owner", PartyColumns.Constraint("Owner"));
            table.HasCheckConstraint("CK_VehicleOperatingAgreements_Operator", PartyColumns.Constraint("Operator"));
            table.HasCheckConstraint("CK_VehicleOperatingAgreements_Period", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.OwnerType).HasEnumCode();
        builder.Property(a => a.OperatorType).HasEnumCode();
        builder.Property(a => a.AgreementType).HasEnumCode();
        builder.Property(a => a.Status).HasEnumCode();
        builder.Property(a => a.RejectionReason).HasMaxLength(VehicleOperatingAgreement.ReasonMaxLength);
        builder.Property(a => a.TerminationReason).HasMaxLength(VehicleOperatingAgreement.ReasonMaxLength);
        builder.HasOne<VehicleDocument>().WithMany().HasForeignKey(a => a.AgreementDocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(a => a.RowVersion).IsRowVersion().IsRequired();

        // Conflicts are checked within the vehicle aggregate (whose row version serializes them); these serve look-ups.
        builder.HasIndex(a => new { a.VehicleId, a.Status });
        builder.HasIndex(a => new { a.OperatorUserId, a.Status }).HasFilter("[OperatorUserId] IS NOT NULL");
        builder.HasIndex(a => new { a.OperatorOrganizationId, a.Status }).HasFilter("[OperatorOrganizationId] IS NOT NULL");
        builder.HasIndex(a => new { a.OwnerUserId, a.Status }).HasFilter("[OwnerUserId] IS NOT NULL");
        builder.HasIndex(a => new { a.OwnerOrganizationId, a.Status }).HasFilter("[OwnerOrganizationId] IS NOT NULL");
        builder.HasIndex(a => new { a.Status, a.SubmittedAt });

        builder.Ignore(a => a.Owner);
        builder.Ignore(a => a.Operator);
    }
}
