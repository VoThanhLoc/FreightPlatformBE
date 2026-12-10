using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organizations.Domain.Addresses;
using Organizations.Domain.Audit;
using Organizations.Domain.Documents;
using Organizations.Domain.Invitations;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Infrastructure.Persistence;

/// <summary>
/// The Organizations module's DbContext. Owns schema <c>organizations</c> only. Identity users are referenced by id
/// (<c>UserId</c>, <c>CreatedByUserId</c>, ...) without foreign keys: Identity's tables are never mapped here.
/// </summary>
public sealed class OrganizationsDbContext(DbContextOptions<OrganizationsDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "organizations";

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<OrganizationRole> OrganizationRoles => Set<OrganizationRole>();

    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();

    public DbSet<OrganizationMemberRole> OrganizationMemberRoles => Set<OrganizationMemberRole>();

    public DbSet<OrganizationInvitation> OrganizationInvitations => Set<OrganizationInvitation>();

    public DbSet<OrganizationInvitationRole> OrganizationInvitationRoles => Set<OrganizationInvitationRole>();

    public DbSet<OrganizationDocument> OrganizationDocuments => Set<OrganizationDocument>();

    public DbSet<OrganizationAddress> OrganizationAddresses => Set<OrganizationAddress>();

    public DbSet<OrganizationAuditEntry> OrganizationAuditEntries => Set<OrganizationAuditEntry>();

    /// <summary>
    /// EF Core's own "save failed" log entry is disabled for this context. SQL Server's duplicate-key message quotes the key
    /// value, which for this schema can be personal data (an invitation's recipient e-mail or phone). Every save failure is
    /// still handled: unique and concurrency violations are expected outcomes of <see cref="OrganizationsUnitOfWork"/>
    /// (returned as 409s), and any other failure propagates to the global exception handler, which logs it once.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        optionsBuilder.ConfigureWarnings(warnings => warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.SaveChangesFailed));
        base.OnConfiguring(optionsBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrganizationsDbContext).Assembly);
    }
}
