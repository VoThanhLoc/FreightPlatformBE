using Drivers.Domain.Affiliations;
using Drivers.Domain.Assignments;
using Freight.Api.IntegrationTests.SqlServer;
using Freight.Api.IntegrationTests.Organizations;
using Microsoft.EntityFrameworkCore;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Drivers;

/// <summary>
/// Real SQL Server: an assignment being created while the driver stops being assignable (affiliation terminated, driver
/// deactivated or suspended). The deterministic tests hold one request just before its commit (<see cref="SaveGate"/>), after
/// it read everything it decides on, and complete the rival request in between: exactly the interleaving in which both used
/// to commit and an assignment survived for a driver who no longer held it. The free-running test repeats the race without
/// a gate.
/// </summary>
public sealed class DriversConcurrencyTests(DriversDatabaseFixture db) : IClassFixture<DriversDatabaseFixture>
{
    [SqlServerFact]
    public Task Assignment_held_before_commit_loses_to_a_concurrent_affiliation_termination() =>
        AssignmentLosesToConcurrentEndingAsync(EndingKind.TerminateAffiliation);

    [SqlServerFact]
    public Task Assignment_held_before_commit_loses_to_a_concurrent_driver_deactivation() =>
        AssignmentLosesToConcurrentEndingAsync(EndingKind.DeactivateDriver);

    [SqlServerFact]
    public Task Assignment_held_before_commit_loses_to_a_concurrent_driver_suspension() =>
        AssignmentLosesToConcurrentEndingAsync(EndingKind.SuspendDriver);

    [SqlServerFact]
    public async Task Termination_held_before_commit_loses_to_a_concurrent_assignment_and_a_retry_ends_it()
    {
        var s = await ArrangeAsync();
        var hold = db.Gate.HoldNext(context => context.ChangeTracker.Entries<DriverAffiliation>()
            .Any(e => e.State == EntityState.Modified && e.Entity.Status == AffiliationStatus.Terminated));

        var terminating = db.SendGatedAsync(HttpMethod.Post, $"/api/organizations/{s.Org}/driver-affiliations/{s.AffiliationId}/terminate", s.Owner, new { reason = "Contract ended." });
        await hold.Reached;
        var created = await db.SendGatedAsync(HttpMethod.Post, "/api/driver-assignments", s.Owner, DriversDatabaseFixture.Assignment(s.DriverId, s.VehicleId, s.Org));
        hold.Release();
        var terminated = await terminating;

        Assert.Equal(201, (int)created.StatusCode);
        Assert.Equal(409, (int)terminated.StatusCode);
        Assert.Equal("Driver.ConcurrentModification", await ErrorCodeAsync(terminated));

        // The losing termination wrote nothing: still affiliated, and the assignment (valid for an affiliated driver) stands.
        Assert.Equal(["ACTIVE"], await db.QueryAsync("SELECT Status FROM [drivers].[DriverAffiliations] WHERE Id = @a", ("@a", s.AffiliationId)));
        Assert.Equal(["0"], await AuditCountAsync(s.DriverId, "AFFILIATION_TERMINATED"));
        Assert.Equal(["ACTIVE"], await AssignmentStatusesAsync(s.DriverId));

        // A retry sees the assignment and ends it with the affiliation.
        await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{s.Org}/driver-affiliations/{s.AffiliationId}/terminate", s.Owner, new { reason = "Contract ended." });
        Assert.Equal(["ENDED"], await AssignmentStatusesAsync(s.DriverId));
    }

    [SqlServerFact]
    public async Task Racing_assignment_creation_and_termination_never_leaves_an_assignment_for_a_terminated_affiliation()
    {
        for (var round = 0; round < 10; round++)
        {
            var s = await ArrangeAsync();
            var deadlocksBefore = DeadlockVictimsLogged();
            var responses = await Task.WhenAll(
                db.SendAsync(HttpMethod.Post, "/api/driver-assignments", s.Owner, DriversDatabaseFixture.Assignment(s.DriverId, s.VehicleId, s.Org)),
                db.SendAsync(HttpMethod.Post, $"/api/organizations/{s.Org}/driver-affiliations/{s.AffiliationId}/terminate", s.Owner, new { reason = "Contract ended." }));

            // 404: the termination committed first and the organization no longer sees the driver.
            // 500 is tolerated only for a request SQL Server chose as a deadlock victim (error 1205) while it was reading:
            // under the database's locking READ COMMITTED a plain SELECT can deadlock with the other request's commit, and no
            // layer maps that to 409 yet; an open defect, see docs/architecture/technical-debt.md, TD-001. The victim
            // writes nothing, and the invariant below is asserted either way.
            var codes = responses.Select(r => (int)r.StatusCode).ToList();
            var unexpected = codes.Where(code => code is not (200 or 201 or 404 or 409 or 422 or 500)).ToList();
            Assert.True(unexpected.Count == 0, $"Round {round}: unexpected status {string.Join(", ", unexpected)}.");
            Assert.True(
                codes.Count(code => code == 500) <= DeadlockVictimsLogged() - deadlocksBefore,
                $"Round {round}: a 500 that was not a deadlock victim; logged SQL errors: {LoggedSqlErrors()}.");
            var affiliation = Assert.Single(await db.QueryAsync("SELECT Status FROM [drivers].[DriverAffiliations] WHERE Id = @a", ("@a", s.AffiliationId)));
            var active = await AssignmentStatusesAsync(s.DriverId, "ACTIVE");
            Assert.False(affiliation == "TERMINATED" && active.Count > 0, $"Round {round}: an ACTIVE assignment survived the termination.");
        }
    }

    private async Task AssignmentLosesToConcurrentEndingAsync(EndingKind ending)
    {
        var s = await ArrangeAsync();
        var hold = db.Gate.HoldNext(context => context.ChangeTracker.Entries<DriverVehicleAssignment>().Any(e => e.State == EntityState.Added));

        var creating = db.SendGatedAsync(HttpMethod.Post, "/api/driver-assignments", s.Owner, DriversDatabaseFixture.Assignment(s.DriverId, s.VehicleId, s.Org));
        await hold.Reached;
        var (path, actor, expectedStatus) = ending switch
        {
            EndingKind.TerminateAffiliation => ($"/api/organizations/{s.Org}/driver-affiliations/{s.AffiliationId}/terminate", s.Owner, "TERMINATED"),
            EndingKind.DeactivateDriver => ("/api/drivers/me/deactivate", s.DriverUser, "INACTIVE"),
            _ => ($"/api/platform/driver-verifications/drivers/{s.DriverId}/suspend", s.Admin, "SUSPENDED"),
        };
        var ended = await db.SendGatedAsync(HttpMethod.Post, path, actor, new { reason = "Stopped." });
        hold.Release();
        var created = await creating;

        Assert.Equal(200, (int)ended.StatusCode);
        Assert.Equal(409, (int)created.StatusCode);
        Assert.Equal("Driver.ConcurrentModification", await ErrorCodeAsync(created));

        // No partial write of the losing request: no assignment row, no audit entry; the ending is committed.
        Assert.Empty(await AssignmentStatusesAsync(s.DriverId));
        Assert.Equal(["0"], await AuditCountAsync(s.DriverId, "ASSIGNMENT_CREATED"));
        var state = ending == EndingKind.TerminateAffiliation
            ? await db.QueryAsync("SELECT Status FROM [drivers].[DriverAffiliations] WHERE Id = @a", ("@a", s.AffiliationId))
            : await db.QueryAsync("SELECT Status FROM [drivers].[Drivers] WHERE Id = @d", ("@d", s.DriverId));
        Assert.Equal([expectedStatus], state);

        // A retry of the assignment is refused for the new reason.
        var retried = await db.SendAsync(HttpMethod.Post, "/api/driver-assignments", s.Owner, DriversDatabaseFixture.Assignment(s.DriverId, s.VehicleId, s.Org));
        Assert.Contains((int)retried.StatusCode, new[] { 404, 422 });
        Assert.Empty(await AssignmentStatusesAsync(s.DriverId));
    }

    private async Task<Scenario> ArrangeAsync()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var org = await db.CreateOrganizationAsync(owner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin, org);
        var (driverUser, driverId, affiliationId) = await db.AddAffiliatedDriverAsync(org, owner, admin);
        return new Scenario(admin, owner, org, vehicleId, driverUser, driverId, affiliationId);
    }

    private Task<List<string>> AssignmentStatusesAsync(Guid driverId, string? status = null) => status is null
        ? db.QueryAsync("SELECT Status FROM [drivers].[DriverVehicleAssignments] WHERE DriverId = @d", ("@d", driverId))
        : db.QueryAsync("SELECT Status FROM [drivers].[DriverVehicleAssignments] WHERE DriverId = @d AND Status = @s", ("@d", driverId), ("@s", status));

    /// <summary>SQL Server error numbers of exceptions the API logged (numbers only: no data).</summary>
    private string LoggedSqlErrors() => string.Join(", ", LoggedSqlExceptions().Select(e => e.Number).Distinct());

    private int DeadlockVictimsLogged() => LoggedSqlExceptions().Count(e => e.Number == 1205);

    private IEnumerable<Microsoft.Data.SqlClient.SqlException> LoggedSqlExceptions() => db.Factory.Logs.Entries.ToList()
        .Select(e => e.Exception?.InnerException as Microsoft.Data.SqlClient.SqlException ?? e.Exception as Microsoft.Data.SqlClient.SqlException)
        .OfType<Microsoft.Data.SqlClient.SqlException>();

    private Task<List<string>> AuditCountAsync(Guid driverId, string action) => db.QueryAsync(
        "SELECT COUNT(*) FROM [drivers].[DriverAuditEntries] WHERE DriverId = @d AND Action = @a", ("@d", driverId), ("@a", action));

    private enum EndingKind
    {
        TerminateAffiliation,
        DeactivateDriver,
        SuspendDriver,
    }

    private sealed record Scenario(TestUser Admin, TestUser Owner, Guid Org, Guid VehicleId, TestUser DriverUser, Guid DriverId, Guid AffiliationId);
}
