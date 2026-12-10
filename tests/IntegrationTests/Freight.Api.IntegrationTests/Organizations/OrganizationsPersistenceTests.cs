using Freight.Api.IntegrationTests.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Organizations.Application.Abstractions;
using Organizations.Domain.Invitations;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;
using Organizations.Infrastructure.Persistence;

namespace Freight.Api.IntegrationTests.Organizations;

/// <summary>EF Core mappings, migration, constraints and transactions of the Organizations module on real SQL Server (opt-in).</summary>
public sealed class OrganizationsPersistenceTests(OrganizationsDatabaseFixture db) : IClassFixture<OrganizationsDatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static Organization NewOrganization(Guid ownerUserId, string? code = null)
    {
        Assert.True(OrganizationDetails.TryCreate("Persistence Org", OrganizationType.Shipper, null, null, null, out var details, out _));
        return Organization.Create(code ?? $"P-{Guid.NewGuid():N}"[..20], details, ownerUserId, Now);
    }

    private async Task<Guid> SaveNewOrganizationAsync(Guid ownerUserId)
    {
        var organization = NewOrganization(ownerUserId);
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationRepository>().Add(organization);
            Assert.Equal(SaveOutcome.Saved, await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        });
        return organization.Id;
    }

    [SqlServerFact]
    public async Task Migration_creates_the_organizations_schema_with_its_own_history_table()
    {
        var tables = await db.QueryAsync("SELECT s.name + '.' + t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE s.name = 'organizations' ORDER BY 1");

        Assert.Equal(
            [
                "organizations.__EFMigrationsHistory", "organizations.OrganizationAddresses", "organizations.OrganizationAuditLog",
                "organizations.OrganizationDocuments", "organizations.OrganizationInvitationRoles", "organizations.OrganizationInvitations",
                "organizations.OrganizationMemberRoles", "organizations.OrganizationMembers", "organizations.OrganizationRoles", "organizations.Organizations",
            ],
            tables);
        Assert.Contains(await db.QueryAsync("SELECT MigrationId FROM [organizations].[__EFMigrationsHistory]"), m => m.EndsWith("_InitialOrganizations", StringComparison.Ordinal));
        Assert.DoesNotContain(await db.QueryAsync("SELECT MigrationId FROM [identity].[__EFMigrationsHistory]"), m => m.Contains("Organizations", StringComparison.Ordinal));
        await db.WithScopeAsync(async services => Assert.Empty(await services.GetRequiredService<OrganizationsDbContext>().Database.GetPendingMigrationsAsync()));
    }

    [SqlServerFact]
    public async Task No_foreign_key_crosses_the_module_schema_and_no_global_role_is_added()
    {
        var crossSchema = await db.QueryAsync("""
            SELECT fk.name FROM sys.foreign_keys fk
            JOIN sys.tables parent ON parent.object_id = fk.parent_object_id
            JOIN sys.tables referenced ON referenced.object_id = fk.referenced_object_id
            WHERE parent.schema_id <> referenced.schema_id
            """);
        Assert.Empty(crossSchema);

        var referencingIdentity = await db.QueryAsync("""
            SELECT fk.name FROM sys.foreign_keys fk
            JOIN sys.tables parent ON parent.object_id = fk.parent_object_id
            JOIN sys.tables referenced ON referenced.object_id = fk.referenced_object_id
            WHERE SCHEMA_NAME(parent.schema_id) = 'organizations' AND SCHEMA_NAME(referenced.schema_id) <> 'organizations'
            """);
        Assert.Empty(referencingIdentity);

        Assert.Equal(["PLATFORM_ADMIN"], await db.QueryAsync("SELECT Code FROM [identity].[Roles]"));
    }

    [SqlServerFact]
    public async Task Unique_and_filtered_indexes_are_created()
    {
        var indexes = await db.QueryAsync("""
            SELECT OBJECT_NAME(i.object_id) + '.' + i.name + ':' + ISNULL(i.filter_definition, '')
            FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id
            WHERE SCHEMA_NAME(t.schema_id) = 'organizations' AND i.is_unique = 1 AND i.is_primary_key = 0
            ORDER BY 1
            """);

        Assert.Equal(
            [
                "OrganizationAddresses.UX_OrganizationAddresses_OrganizationId_Registered:([AddressType]='REGISTERED')",
                "OrganizationDocuments.IX_OrganizationDocuments_FileStorageKey:",
                "OrganizationInvitations.IX_OrganizationInvitations_TokenHash:",
                "OrganizationInvitations.UX_OrganizationInvitations_Recipient_Pending:([Status]='PENDING')",
                "OrganizationMembers.UX_OrganizationMembers_OrganizationId_UserId_Current:([Status]<>'REMOVED')",
                "OrganizationRoles.IX_OrganizationRoles_OrganizationId_Code:",
                "OrganizationRoles.IX_OrganizationRoles_OrganizationId_Name:",
                "Organizations.IX_Organizations_OrganizationCode:",
            ],
            indexes);
    }

    [SqlServerFact]
    public async Task An_organization_is_saved_with_its_default_roles_and_owner_in_one_transaction_and_reloaded()
    {
        var ownerUserId = Guid.NewGuid();
        var organizationId = await SaveNewOrganizationAsync(ownerUserId);

        await db.WithScopeAsync(async services =>
        {
            var organization = await services.GetRequiredService<IOrganizationRepository>().GetAggregateAsync(organizationId, CancellationToken.None);
            Assert.NotNull(organization);
            Assert.Equal(OrganizationRoleCodes.All.Count, organization.Roles.Count);
            var owner = Assert.Single(organization.Members);
            Assert.Equal(ownerUserId, owner.UserId);
            Assert.Equal([OrganizationRoleCodes.Owner], organization.RoleCodesOf(owner));
            Assert.Equal(OrganizationType.Shipper, organization.OrganizationType);
        });

        Assert.Equal(["SHIPPER:ACTIVE"], await db.QueryAsync("SELECT OrganizationType + ':' + Status FROM [organizations].[Organizations] WHERE Id = @id", ("@id", organizationId)));
    }

    [SqlServerFact]
    public async Task A_failed_creation_leaves_no_partial_organization_roles_or_members()
    {
        var first = NewOrganization(Guid.NewGuid());
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationRepository>().Add(first);
            await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        });

        var duplicateOwner = Guid.NewGuid();
        var duplicate = NewOrganization(duplicateOwner, first.OrganizationCode);
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationRepository>().Add(duplicate);
            Assert.Equal(SaveOutcome.UniqueConstraintViolation, await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        });

        Assert.Equal(["0"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationRoles] WHERE OrganizationId = @id", ("@id", duplicate.Id)));
        Assert.Equal(["0"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationMembers] WHERE UserId = @user", ("@user", duplicateOwner)));
    }

    [SqlServerFact]
    public async Task A_user_cannot_have_two_current_memberships_but_may_rejoin_after_removal()
    {
        var organizationId = await SaveNewOrganizationAsync(Guid.NewGuid());
        var memberId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        const string Insert = "INSERT INTO [organizations].[OrganizationMembers] (Id, OrganizationId, UserId, Status, JoinedAt, CreatedAt, UpdatedAt) VALUES (@id, @org, @user, @status, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET())";

        await db.ExecuteSqlAsync(Insert, ("@id", memberId), ("@org", organizationId), ("@user", userId), ("@status", "ACTIVE"));
        var duplicate = await Assert.ThrowsAsync<SqlException>(() => db.ExecuteSqlAsync(Insert, ("@id", Guid.NewGuid()), ("@org", organizationId), ("@user", userId), ("@status", "SUSPENDED")));
        Assert.Equal(2601, duplicate.Number);

        await db.ExecuteSqlAsync("UPDATE [organizations].[OrganizationMembers] SET Status = 'REMOVED' WHERE Id = @id", ("@id", memberId));
        await db.ExecuteSqlAsync(Insert, ("@id", Guid.NewGuid()), ("@org", organizationId), ("@user", userId), ("@status", "ACTIVE"));
        Assert.Equal(["2"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationMembers] WHERE UserId = @user", ("@user", userId)));
    }

    [SqlServerFact]
    public async Task Concurrent_changes_to_the_same_organization_cannot_both_commit()
    {
        var ownerUserId = Guid.NewGuid();
        var organization = NewOrganization(ownerUserId);
        var first = organization.AddMember(Guid.NewGuid(), [organization.FindRole(OrganizationRoleCodes.Admin)!.Id], ownerUserId, Now);
        var second = organization.AddMember(Guid.NewGuid(), [organization.FindRole(OrganizationRoleCodes.Admin)!.Id], ownerUserId, Now);
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationRepository>().Add(organization);
            Assert.Equal(SaveOutcome.Saved, await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        });

        // Two requests load the same aggregate and change different members; only the first commit succeeds.
        await using var scopeA = db.Factory.Services.CreateAsyncScope();
        await using var scopeB = db.Factory.Services.CreateAsyncScope();
        var orgA = (await scopeA.ServiceProvider.GetRequiredService<IOrganizationRepository>().GetAggregateAsync(organization.Id, CancellationToken.None))!;
        var orgB = (await scopeB.ServiceProvider.GetRequiredService<IOrganizationRepository>().GetAggregateAsync(organization.Id, CancellationToken.None))!;

        orgA.SuspendMember(first.Id, Now.AddMinutes(1));
        orgB.AssignRole(second.Id, OrganizationRoleCodes.Driver, ownerUserId, Now.AddMinutes(1));

        Assert.Equal(SaveOutcome.Saved, await scopeA.ServiceProvider.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Equal(SaveOutcome.ConcurrencyConflict, await scopeB.ServiceProvider.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Equal(["0"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationMemberRoles] WHERE OrganizationMemberId = @m AND OrganizationRoleId = @r", ("@m", second.Id), ("@r", organization.FindRole(OrganizationRoleCodes.Driver)!.Id)));
    }

    [SqlServerFact]
    public async Task Invitation_lifecycle_is_persisted_and_only_one_pending_invitation_per_recipient_is_allowed()
    {
        var ownerUserId = Guid.NewGuid();
        var organizationId = await SaveNewOrganizationAsync(ownerUserId);
        Guid roleId = default;
        await db.WithScopeAsync(async services =>
        {
            var aggregate = await services.GetRequiredService<IOrganizationRepository>().GetAggregateAsync(organizationId, CancellationToken.None);
            roleId = aggregate!.FindRole(OrganizationRoleCodes.Member)!.Id;
        });

        Assert.True(InvitationRecipient.TryCreate("Persist@Example.com", null, out var recipient, out _));
        var hash = System.Security.Cryptography.RandomNumberGenerator.GetBytes(OrganizationInvitation.TokenHashLength);
        var invitation = OrganizationInvitation.Create(organizationId, recipient, hash, [roleId], ownerUserId, Now, TimeSpan.FromDays(7));
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationInvitationRepository>().Add(invitation);
            Assert.Equal(SaveOutcome.Saved, await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        });

        // A second pending invitation for the same recipient violates the filtered unique index.
        var duplicate = OrganizationInvitation.Create(organizationId, recipient, System.Security.Cryptography.RandomNumberGenerator.GetBytes(32), [roleId], ownerUserId, Now, TimeSpan.FromDays(7));
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationInvitationRepository>().Add(duplicate);
            Assert.Equal(SaveOutcome.UniqueConstraintViolation, await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        });

        // The handled violation must not put the recipient (a duplicate key value in SQL Server's message) into the logs.
        Assert.Empty(db.Factory.Logs.Entries
            .Where(e => e.Message.Contains("persist@example.com", StringComparison.OrdinalIgnoreCase) || (e.Exception?.ToString().Contains("persist@example.com", StringComparison.OrdinalIgnoreCase) ?? false))
            .Select(e => $"{e.Category} {e.Level} {(e.Message.Contains("persist@example.com", StringComparison.OrdinalIgnoreCase) ? "message" : "exception")}"));

        await db.WithScopeAsync(async services =>
        {
            var loaded = await services.GetRequiredService<IOrganizationInvitationRepository>().GetByTokenHashAsync(hash, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.Equal("persist@example.com", loaded.RecipientIdentifier);
            Assert.Equal(roleId, Assert.Single(loaded.Roles).OrganizationRoleId);
            loaded.Revoke(ownerUserId, Now.AddHours(1));
            Assert.Equal(SaveOutcome.Saved, await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        });

        Assert.Equal(["EMAIL:REVOKED"], await db.QueryAsync("SELECT RecipientType + ':' + Status FROM [organizations].[OrganizationInvitations] WHERE Id = @id", ("@id", invitation.Id)));
        Assert.Equal(["32"], await db.QueryAsync("SELECT DATALENGTH(TokenHash) FROM [organizations].[OrganizationInvitations] WHERE Id = @id", ("@id", invitation.Id)));

        // Once revoked, a new pending invitation for the same recipient is allowed.
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationInvitationRepository>().Add(duplicate);
            Assert.Equal(SaveOutcome.Saved, await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        });
    }

    [SqlServerFact]
    public async Task Concurrent_responses_to_one_invitation_cannot_both_commit()
    {
        var ownerUserId = Guid.NewGuid();
        var organizationId = await SaveNewOrganizationAsync(ownerUserId);
        Guid roleId = default;
        await db.WithScopeAsync(async services =>
            roleId = (await services.GetRequiredService<IOrganizationRepository>().GetAggregateAsync(organizationId, CancellationToken.None))!.FindRole(OrganizationRoleCodes.Member)!.Id);
        Assert.True(InvitationRecipient.TryCreate("race@example.com", null, out var recipient, out _));
        var hash = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationInvitationRepository>().Add(OrganizationInvitation.Create(organizationId, recipient, hash, [roleId], ownerUserId, Now, TimeSpan.FromDays(7)));
            await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        });

        await using var scopeA = db.Factory.Services.CreateAsyncScope();
        await using var scopeB = db.Factory.Services.CreateAsyncScope();
        var a = (await scopeA.ServiceProvider.GetRequiredService<IOrganizationInvitationRepository>().GetByTokenHashAsync(hash, CancellationToken.None))!;
        var b = (await scopeB.ServiceProvider.GetRequiredService<IOrganizationInvitationRepository>().GetByTokenHashAsync(hash, CancellationToken.None))!;
        a.Reject(Guid.NewGuid(), Now.AddMinutes(1));
        b.Revoke(ownerUserId, Now.AddMinutes(1));

        Assert.Equal(SaveOutcome.Saved, await scopeA.ServiceProvider.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Equal(SaveOutcome.ConcurrencyConflict, await scopeB.ServiceProvider.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None));
    }

    [SqlServerFact]
    public async Task Removed_members_stay_as_history_and_are_not_loaded_into_the_aggregate()
    {
        var ownerUserId = Guid.NewGuid();
        var organization = NewOrganization(ownerUserId);
        var member = organization.AddMember(Guid.NewGuid(), [organization.FindRole(OrganizationRoleCodes.Driver)!.Id], ownerUserId, Now);
        organization.RemoveMember(member.Id, Now.AddDays(1));
        await db.WithScopeAsync(async services =>
        {
            services.GetRequiredService<IOrganizationRepository>().Add(organization);
            await services.GetRequiredService<IOrganizationsUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        });

        await db.WithScopeAsync(async services =>
        {
            var loaded = (await services.GetRequiredService<IOrganizationRepository>().GetAggregateAsync(organization.Id, CancellationToken.None))!;
            Assert.Single(loaded.Members);
            var history = await services.GetRequiredService<IOrganizationReadStore>().GetMemberAsync(organization.Id, member.Id, CancellationToken.None);
            Assert.Equal(OrganizationMemberStatus.Removed, history!.Status);
            Assert.NotNull(history.LeftAt);
        });
    }
}
