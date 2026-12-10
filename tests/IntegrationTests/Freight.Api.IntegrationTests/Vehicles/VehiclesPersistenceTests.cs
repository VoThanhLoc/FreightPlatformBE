using Freight.Api.IntegrationTests.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Vehicles.Application.Abstractions;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.Vehicles;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>Real SQL Server: schema, migration, constraints, row versions and transactions of the Vehicles module.</summary>
public sealed class VehiclesPersistenceTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    [SqlServerFact]
    public async Task The_migration_creates_only_the_vehicles_schema_with_its_own_history_and_seeded_master_data()
    {
        Assert.Equal(
            new[] {"__EFMigrationsHistory", "InspectionExpiryReminders", "VehicleAuditEntries", "VehicleBodyTypes", "VehicleDocuments", "VehicleInspections",
             "VehicleOperatingAgreements", "VehicleOwnerships", "Vehicles", "VehicleTypeBodyTypes", "VehicleTypes"}.Order(StringComparer.Ordinal),
            (await db.QueryAsync("SELECT t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE s.name = 'vehicles'")).Order(StringComparer.Ordinal));
        Assert.Equal(["20261210163931_InitialVehicles"], await db.QueryAsync("SELECT MigrationId FROM [vehicles].[__EFMigrationsHistory]"));

        // No foreign key leaves the schema (users and organizations are referenced by id only).
        Assert.Equal(["0"], await db.QueryAsync("""
            SELECT COUNT(*) FROM sys.foreign_keys fk
            JOIN sys.tables p ON p.object_id = fk.parent_object_id JOIN sys.tables r ON r.object_id = fk.referenced_object_id
            WHERE SCHEMA_NAME(p.schema_id) = 'vehicles' AND SCHEMA_NAME(r.schema_id) <> 'vehicles'
            """));

        Assert.Equal(["CONTAINER", "FLATBED", "BOX", "REFRIGERATED", "TANKER", "DUMP", "CURTAIN_SIDE", "OTHER"], await db.QueryAsync("SELECT Code FROM [vehicles].[VehicleBodyTypes] ORDER BY SortOrder"));
        Assert.Equal(["TRUCK", "TRACTOR", "TRAILER", "VAN", "PICKUP", "OTHER"], await db.QueryAsync("SELECT Code FROM [vehicles].[VehicleTypes] ORDER BY SortOrder"));
        Assert.Equal(["0"], await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[VehicleTypeBodyTypes] c JOIN [vehicles].[VehicleTypes] t ON t.Id = c.VehicleTypeId WHERE t.Code = 'TRACTOR'"));

        var indexes = await db.QueryAsync("SELECT i.name + '|' + ISNULL(i.filter_definition, '') FROM sys.indexes i WHERE i.is_unique = 1 AND i.has_filter = 1 AND OBJECT_SCHEMA_NAME(i.object_id) = 'vehicles'");
        Assert.Contains("UX_Vehicles_LicensePlate_InService|([Status]<>'DECOMMISSIONED')", indexes);
        Assert.Contains("UX_VehicleOwnerships_VehicleId_Pending|([Status]='PENDING_VERIFICATION')", indexes);
        Assert.Contains("UX_VehicleOwnerships_VehicleId_Verified|([Status]='VERIFIED')", indexes);
        Assert.Contains("UX_VehicleInspections_VehicleId_InspectionNumber|([VerificationStatus]<>'REJECTED')", indexes);
    }

    [SqlServerFact]
    public async Task Vehicles_round_trip_with_exact_decimals_and_enum_codes()
    {
        var owner = await db.SignUpAsync();
        var vehicleId = await db.RegisterVehicleAsync(owner);

        Assert.Equal(["15000.50|8000.00|2.45|40.25|ACTIVE|MANUAL"], await db.QueryAsync(
            "SELECT CONCAT(DesignGrossWeight, '|', PayloadCapacity, '|', Width, '|', Volume, '|', Status, '|', TransmissionType) FROM [vehicles].[Vehicles] WHERE Id = @id", ("@id", vehicleId)));
        Assert.Equal(["USER|REGISTRATION|PENDING_VERIFICATION"], await db.QueryAsync(
            "SELECT CONCAT(OwnerType, '|', ClaimType, '|', Status) FROM [vehicles].[VehicleOwnerships] WHERE VehicleId = @id", ("@id", vehicleId)));
        Assert.Equal(["OWNERSHIP_CLAIMED", "VEHICLE_REGISTERED"], (await db.QueryAsync("SELECT Action FROM [vehicles].[VehicleAuditEntries] WHERE VehicleId = @id", ("@id", vehicleId))).Order(StringComparer.Ordinal));
    }

    [SqlServerFact]
    public async Task Database_constraints_reject_inconsistent_rows_written_around_the_domain()
    {
        var owner = await db.SignUpAsync();
        var vehicleId = await db.RegisterVehicleAsync(owner);

        await AssertSqlFailsAsync("UPDATE [vehicles].[Vehicles] SET PayloadCapacity = DesignGrossWeight + 1 WHERE Id = @id", vehicleId);
        await AssertSqlFailsAsync("UPDATE [vehicles].[Vehicles] SET HasTrailer = 1 WHERE Id = @id", vehicleId);
        await AssertSqlFailsAsync("UPDATE [vehicles].[VehicleOwnerships] SET OwnerOrganizationId = NEWID() WHERE VehicleId = @id", vehicleId);
        await AssertSqlFailsAsync("UPDATE [vehicles].[VehicleOwnerships] SET OwnershipEndDate = DATEADD(day, -1, OwnershipStartDate) WHERE VehicleId = @id", vehicleId);

        // A second pending claim or a second verified owner is impossible even when written directly.
        await AssertSqlFailsAsync("""
            INSERT INTO [vehicles].[VehicleOwnerships] (Id, VehicleId, OwnerType, OwnerUserId, OwnerOrganizationId, ClaimType, OwnershipStartDate, Status, RequestedByUserId, CreatedAt, UpdatedAt)
            SELECT NEWID(), VehicleId, OwnerType, OwnerUserId, NULL, 'TRANSFER', OwnershipStartDate, 'PENDING_VERIFICATION', RequestedByUserId, CreatedAt, UpdatedAt
            FROM [vehicles].[VehicleOwnerships] WHERE VehicleId = @id
            """, vehicleId, expectedNumber: 2601);
    }

    [SqlServerFact]
    public async Task A_licence_plate_is_unique_among_vehicles_in_service_and_freed_by_decommissioning()
    {
        var first = await db.SignUpAsync();
        var second = await db.SignUpAsync();
        var plate = NewPlate();
        var vehicleId = await db.RegisterVehicleAsync(first, plate: plate);

        var duplicate = await db.SendAsync(HttpMethod.Post, "/api/vehicles", second, new { licensePlate = plate[..3] + "-" + plate[3..], specification = Specification(), ownerType = "USER", ownershipStartDate = "2025-06-01" });
        Assert.Equal(409, (int)duplicate.StatusCode);
        Assert.Equal("Vehicle.LicensePlateInUse", await ErrorCodeAsync(duplicate));

        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", first, new { status = "DECOMMISSIONED" });
        await db.RegisterVehicleAsync(second, plate: plate);
        Assert.Equal(["2"], await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[Vehicles] WHERE LicensePlate = @plate", ("@plate", plate)));

        // The licence plate never reaches the logs (SQL Server quotes it in duplicate-key messages).
        Assert.DoesNotContain(db.Factory.Logs.Entries, e => e.Message.Contains(plate, StringComparison.Ordinal) || (e.Exception?.ToString().Contains(plate, StringComparison.Ordinal) ?? false));
    }

    [SqlServerFact]
    public async Task Concurrent_registrations_of_one_plate_create_exactly_one_vehicle()
    {
        var users = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => db.SignUpAsync()));
        var plate = NewPlate();

        var responses = await Task.WhenAll(users.Select(user => db.SendAsync(HttpMethod.Post, "/api/vehicles", user, new { licensePlate = plate, specification = Specification(), ownerType = "USER", ownershipStartDate = "2025-06-01" })));

        Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 201));
        Assert.All(responses.Where(r => (int)r.StatusCode != 201), r => Assert.Equal(409, (int)r.StatusCode));
        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[Vehicles] WHERE LicensePlate = @plate", ("@plate", plate)));
        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[VehicleOwnerships] o JOIN [vehicles].[Vehicles] v ON v.Id = o.VehicleId WHERE v.LicensePlate = @plate", ("@plate", plate)));
    }

    [SqlServerFact]
    public async Task A_change_decided_on_a_stale_vehicle_is_rejected_and_leaves_nothing_behind()
    {
        var owner = await db.SignUpAsync();
        var vehicleId = await db.RegisterVehicleAsync(owner);
        var now = DateTimeOffset.UtcNow;

        await db.WithScopeAsync(async first =>
        {
            var vehicleA = (await first.GetRequiredService<IVehicleRepository>().GetAggregateAsync(vehicleId, CancellationToken.None))!;
            await db.WithScopeAsync(async second =>
            {
                var vehicleB = (await second.GetRequiredService<IVehicleRepository>().GetAggregateAsync(vehicleId, CancellationToken.None))!;

                vehicleA.ChangeStatus(VehicleStatus.Inactive, owner.Id, now);
                Assert.Equal(SaveOutcome.Saved, await first.GetRequiredService<IVehiclesUnitOfWork>().SaveChangesAsync(CancellationToken.None));

                // B adds only a child record, but the vehicle row version still detects the stale aggregate.
                InspectionDetails.TryCreate("KD-STALE", null, now.AddDays(-1), InspectionStatus.Passed, now.AddDays(-1), now.AddMonths(6), now, out var details, out _);
                vehicleB.RecordInspection(details!, null, owner.Id, now);
                Assert.Equal(SaveOutcome.ConcurrencyConflict, await second.GetRequiredService<IVehiclesUnitOfWork>().SaveChangesAsync(CancellationToken.None));
            });
        });

        Assert.Equal(["INACTIVE"], await db.QueryAsync("SELECT Status FROM [vehicles].[Vehicles] WHERE Id = @id", ("@id", vehicleId)));
        Assert.Equal(["0"], await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[VehicleInspections] WHERE VehicleId = @id", ("@id", vehicleId)));
    }

    private async Task AssertSqlFailsAsync(string sql, Guid vehicleId, int expectedNumber = 547)
    {
        var exception = await Assert.ThrowsAsync<SqlException>(() => db.ExecuteSqlAsync(sql, ("@id", vehicleId)));
        Assert.Equal(expectedNumber, exception.Number);
    }
}
