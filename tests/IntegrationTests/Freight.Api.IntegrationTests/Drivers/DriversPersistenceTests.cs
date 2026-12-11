using Freight.Api.IntegrationTests.SqlServer;
using Microsoft.Data.SqlClient;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Drivers;

/// <summary>Real SQL Server: schema, migration, seed data, constraints, row versions and concurrency of the Drivers module.</summary>
public sealed class DriversPersistenceTests(DriversDatabaseFixture db) : IClassFixture<DriversDatabaseFixture>
{
    [SqlServerFact]
    public async Task The_migration_creates_only_the_drivers_schema_with_its_own_history_and_seeded_licence_classes()
    {
        Assert.Equal(
            new[] { "__EFMigrationsHistory", "ConcurrencyLocks", "DriverAffiliations", "DriverAuditEntries", "DriverDocuments", "DriverLicenses", "Drivers",
                "DriverVehicleAssignments", "LicenseClasses", "LicenseExpiryReminders" }.Order(StringComparer.Ordinal),
            (await db.QueryAsync("SELECT t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE s.name = 'drivers'")).Order(StringComparer.Ordinal));
        Assert.Equal(["20261211012338_InitialDrivers"], await db.QueryAsync("SELECT MigrationId FROM [drivers].[__EFMigrationsHistory]"));

        // No foreign key leaves the schema (users, organizations and vehicles are referenced by id only).
        Assert.Equal(["0"], await db.QueryAsync("""
            SELECT COUNT(*) FROM sys.foreign_keys fk
            JOIN sys.tables p ON p.object_id = fk.parent_object_id JOIN sys.tables r ON r.object_id = fk.referenced_object_id
            WHERE SCHEMA_NAME(p.schema_id) = 'drivers' AND SCHEMA_NAME(r.schema_id) <> 'drivers'
            """));

        Assert.Equal(["20"], await db.QueryAsync("SELECT COUNT(*) FROM [drivers].[LicenseClasses]"));
        Assert.Equal(["CE|NULL|NULL|1|CURRENT"], await db.QueryAsync(
            "SELECT CONCAT(Code, '|', ISNULL(CAST(MaxVehicleGrossWeight AS varchar), 'NULL'), '|', ISNULL(CAST(MaxTrailerGrossWeight AS varchar), 'NULL'), '|', CAST(AllowsSemiTrailer AS int), '|', Regime) FROM [drivers].[LicenseClasses] WHERE Code = 'CE'"));

        var indexes = await db.QueryAsync("SELECT i.name + '|' + ISNULL(i.filter_definition, '') FROM sys.indexes i WHERE i.is_unique = 1 AND i.has_filter = 1 AND OBJECT_SCHEMA_NAME(i.object_id) = 'drivers'");
        Assert.Contains("UX_DriverAffiliations_DriverId_OrganizationId_Open|([Status]<>'TERMINATED')", indexes);
        // Scoped to the driver: drafts of other drivers never collide (ownership across drivers is the lock-guarded check).
        var onRecord = Assert.Single(indexes, i => i.StartsWith("UX_DriverLicenses_Driver_Number_Class_IssuedOn_OnRecord|", StringComparison.Ordinal));
        Assert.Equal(["DriverId,LicenseNumber,LicenseClassId,IssuedOn"], await db.QueryAsync("""
            SELECT STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.indexes i
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.name = 'UX_DriverLicenses_Driver_Number_Class_IssuedOn_OnRecord'
            """));
        Assert.All(new[] { "'DRAFT'", "'PENDING_VERIFICATION'", "'VERIFIED'" }, status => Assert.Contains(status, onRecord, StringComparison.Ordinal));
        Assert.DoesNotContain("REJECTED", onRecord, StringComparison.Ordinal);
        Assert.Contains("UX_DriverVehicleAssignments_DriverId_OpenEnded|([Status]='ACTIVE' AND [EndDate] IS NULL)", indexes);
        Assert.Contains("UX_DriverVehicleAssignments_VehicleId_Primary_OpenEnded|([Status]='ACTIVE' AND [AssignmentType]='PRIMARY' AND [EndDate] IS NULL)", indexes);
    }

    [SqlServerFact]
    public async Task Concurrent_profile_creation_for_one_account_keeps_one_profile()
    {
        var user = await db.SignUpAsync();
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            db.SendAsync(HttpMethod.Post, "/api/drivers/me", user, new { professionalSinceYear = 2015 })));

        Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 201));
        Assert.All(responses.Where(r => (int)r.StatusCode != 201), r => Assert.Equal(409, (int)r.StatusCode));
        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [drivers].[Drivers] WHERE UserId = @user", ("@user", user.Id)));
    }

    [SqlServerFact]
    public async Task Concurrent_primary_assignments_to_one_vehicle_create_at_most_one()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var org = await db.CreateOrganizationAsync(owner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin, org);
        var drivers = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            drivers.Add((await db.AddAffiliatedDriverAsync(org, owner, admin)).DriverId);
        }

        var responses = await Task.WhenAll(drivers.Select(driverId =>
            db.SendAsync(HttpMethod.Post, "/api/driver-assignments", owner, DriversDatabaseFixture.Assignment(driverId, vehicleId, org))));

        Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 201));
        Assert.All(responses.Where(r => (int)r.StatusCode != 201), r => Assert.Contains((int)r.StatusCode, new[] { 409, 422 }));
        Assert.Equal(["1"], await db.QueryAsync(
            "SELECT COUNT(*) FROM [drivers].[DriverVehicleAssignments] WHERE VehicleId = @v AND Status = 'ACTIVE' AND AssignmentType = 'PRIMARY'", ("@v", vehicleId)));
    }

    [SqlServerFact]
    public async Task Concurrent_assignments_of_one_driver_to_two_vehicles_create_at_most_one()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var org = await db.CreateOrganizationAsync(owner);
        var vehicles = new[] { await db.RegisterVerifiedVehicleAsync(owner, admin, org), await db.RegisterVerifiedVehicleAsync(owner, admin, org) };
        var (_, driverId, _) = await db.AddAffiliatedDriverAsync(org, owner, admin);

        var responses = await Task.WhenAll(vehicles.Select(vehicleId =>
            db.SendAsync(HttpMethod.Post, "/api/driver-assignments", owner, DriversDatabaseFixture.Assignment(driverId, vehicleId, org))));

        Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 201));
        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [drivers].[DriverVehicleAssignments] WHERE DriverId = @d AND Status = 'ACTIVE'", ("@d", driverId)));
    }

    [SqlServerFact]
    public async Task Database_constraints_reject_inconsistent_rows_written_around_the_domain()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var org = await db.CreateOrganizationAsync(owner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin, org);
        var (user, driverId, _) = await db.AddAffiliatedDriverAsync(org, owner, admin);
        await db.SendOkAsync(HttpMethod.Post, "/api/driver-assignments", owner, DriversDatabaseFixture.Assignment(driverId, vehicleId, org), 201);

        // A second open-ended active assignment for the same driver, and a second open-ended PRIMARY for the vehicle.
        await AssertSqlFailsAsync("""
            INSERT INTO [drivers].[DriverVehicleAssignments] (Id, DriverId, VehicleId, AssignedByPartyType, AssignedByPartyId, AssignmentType, StartDate, Status, CreatedByUserId, CreatedAt, UpdatedAt)
            SELECT NEWID(), DriverId, NEWID(), AssignedByPartyType, AssignedByPartyId, 'CO_DRIVER', StartDate, 'ACTIVE', CreatedByUserId, CreatedAt, UpdatedAt
            FROM [drivers].[DriverVehicleAssignments] WHERE DriverId = @id
            """, driverId);
        await AssertSqlFailsAsync("""
            INSERT INTO [drivers].[DriverVehicleAssignments] (Id, DriverId, VehicleId, AssignedByPartyType, AssignedByPartyId, AssignmentType, StartDate, Status, CreatedByUserId, CreatedAt, UpdatedAt)
            SELECT NEWID(), d.Id, a.VehicleId, a.AssignedByPartyType, a.AssignedByPartyId, 'PRIMARY', a.StartDate, 'ACTIVE', a.CreatedByUserId, a.CreatedAt, a.UpdatedAt
            FROM [drivers].[DriverVehicleAssignments] a CROSS JOIN [drivers].[Drivers] d WHERE a.VehicleId = @id AND d.Id <> a.DriverId
            """, vehicleId);

        // Licence dates, a second open affiliation with the same organization, an unknown party type.
        await AssertSqlFailsAsync("UPDATE [drivers].[DriverLicenses] SET ExpiresOn = IssuedOn WHERE DriverId = @id", driverId);
        await AssertSqlFailsAsync("""
            INSERT INTO [drivers].[DriverAffiliations] (Id, DriverId, OrganizationId, AffiliationType, StartDate, Status, CreatedByUserId, CreatedAt, UpdatedAt)
            SELECT NEWID(), DriverId, OrganizationId, 'CONTRACTOR', StartDate, 'ACTIVE', CreatedByUserId, CreatedAt, UpdatedAt FROM [drivers].[DriverAffiliations] WHERE DriverId = @id
            """, driverId);
        await AssertSqlFailsAsync("UPDATE [drivers].[DriverVehicleAssignments] SET AssignedByPartyType = 'ROBOT' WHERE DriverId = @id", driverId);
        Assert.NotEqual(Guid.Empty, user.Id);
    }

    [SqlServerFact]
    public async Task A_licence_record_and_its_reminder_round_trip_with_enum_codes_and_no_number_in_the_audit()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var user = await db.SignUpAsync();
        var driverId = await db.CreateDriverAsync(user);
        var number = DriversDatabaseFixture.NewLicenseNumber();
        var licenseId = await db.AddVerifiedLicenseAsync(user, driverId, admin, "CE", number);

        Assert.Equal([$"{number}|VERIFIED|CE"], await db.QueryAsync(
            "SELECT CONCAT(l.LicenseNumber, '|', l.Status, '|', c.Code) FROM [drivers].[DriverLicenses] l JOIN [drivers].[LicenseClasses] c ON c.Id = l.LicenseClassId WHERE l.Id = @id", ("@id", licenseId)));
        Assert.Equal(["LICENSE_EXPIRING|PENDING"], await db.QueryAsync(
            "SELECT CONCAT(ReminderType, '|', Status) FROM [drivers].[LicenseExpiryReminders] WHERE LicenseId = @id", ("@id", licenseId)));
        Assert.Equal(["0"], await db.QueryAsync(
            "SELECT COUNT(*) FROM [drivers].[DriverAuditEntries] WHERE DriverId = @id AND Details LIKE '%' + @number + '%'", ("@id", driverId), ("@number", number)));
    }

    private async Task AssertSqlFailsAsync(string sql, Guid id) =>
        await Assert.ThrowsAsync<SqlException>(() => db.ExecuteSqlAsync(sql, ("@id", id)));
}
