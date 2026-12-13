using System.Text.Json;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// <c>VehicleDto.permissions</c> over HTTP and real SQL Server: present on every response that returns a vehicle, scoped to
/// the caller and the vehicle, and in parity with what the endpoints actually authorize.
/// </summary>
public sealed class VehiclePermissionsApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    private const string VehicleRead = "VEHICLES.VEHICLE.READ";
    private const string VehicleManage = "VEHICLES.VEHICLE.MANAGE";
    private const string DocumentRead = "VEHICLES.DOCUMENT.READ";
    private const string OwnershipManage = "VEHICLES.OWNERSHIP.MANAGE";
    private const string AgreementRead = "VEHICLES.AGREEMENT.READ";
    private const string AgreementManage = "VEHICLES.AGREEMENT.MANAGE";

    private static readonly string[] All = [VehicleRead, VehicleManage, DocumentRead, OwnershipManage, AgreementRead, AgreementManage];
    private static readonly string[] Reads = [VehicleRead, DocumentRead, AgreementRead];
    private static readonly string[] ManagerRole = [VehicleRead, VehicleManage, DocumentRead, AgreementRead];

    private static readonly string Today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [SqlServerFact]
    public async Task Every_response_returning_a_vehicle_carries_the_callers_effective_permissions()
    {
        // POST /api/vehicles, GET, PUT and POST status for a personal owner.
        var owner = await db.SignUpAsync();
        var registered = await db.SendOkAsync(HttpMethod.Post, "/api/vehicles", owner,
            new { licensePlate = NewPlate(), specification = Specification(), ownerType = "USER", ownershipStartDate = "2025-06-01" }, 201);
        Assert.Equal(JsonValueKind.Array, registered.GetProperty("permissions").ValueKind);
        Assert.Equal(All, Permissions(registered));
        var vehicleId = registered.GetProperty("id").GetGuid();

        Assert.Equal(All, Permissions(await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", owner)));
        Assert.Equal(All, Permissions(await db.SendOkAsync(HttpMethod.Put, $"/api/vehicles/{vehicleId}", owner, new { specification = Specification(7000m) })));
        Assert.Equal(All, Permissions(await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "INACTIVE" })));

        // The same paths for an organization MANAGER: each response is evaluated for that caller, not assumed.
        var admin = await db.SignUpPlatformAdminAsync();
        var orgOwner = await db.SignUpAsync();
        var organization = await db.Inner.CreateOrganizationAsync(orgOwner);
        var orgVehicle = await db.RegisterVerifiedVehicleAsync(orgOwner, admin, organization);
        var (manager, _) = await db.Inner.AddMemberAsync(organization, orgOwner, "MANAGER");

        var managerView = await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{orgVehicle}", manager);
        Assert.Equal("MANAGER", managerView.GetProperty("relation").GetString());
        Assert.Equal(ManagerRole, Permissions(managerView));
        Assert.Equal(ManagerRole, Permissions(await db.SendOkAsync(HttpMethod.Put, $"/api/vehicles/{orgVehicle}", manager, new { specification = Specification(6500m) })));
        Assert.Equal(ManagerRole, Permissions(await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{orgVehicle}/status", manager, new { status = "INACTIVE" })));
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{orgVehicle}/status", manager, new { status = "DECOMMISSIONED" })).StatusCode);

        // Decommissioning keeps the permissions; the terminal state is a domain rule (422), not an authorization failure.
        var decommissioned = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{orgVehicle}/status", orgOwner, new { status = "DECOMMISSIONED" });
        Assert.Equal("DECOMMISSIONED", decommissioned.GetProperty("status").GetString());
        Assert.Equal(All, Permissions(decommissioned));
        var refused = await db.SendAsync(HttpMethod.Put, $"/api/vehicles/{orgVehicle}", orgOwner, new { specification = Specification() });
        Assert.Equal(422, (int)refused.StatusCode);
        Assert.Equal("Vehicle.Decommissioned", await ErrorCodeAsync(refused));

        // The summary list is unchanged: it carries no permissions.
        var list = await db.SendOkAsync(HttpMethod.Get, "/api/vehicles", owner);
        Assert.False(list.GetProperty("items")[0].TryGetProperty("permissions", out _));
    }

    [SqlServerFact]
    public async Task A_suspended_organization_keeps_read_permissions_and_loses_change_permissions()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var orgOwner = await db.SignUpAsync();
        var organization = await db.Inner.CreateOrganizationAsync(orgOwner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(orgOwner, admin, organization);
        Assert.Equal(All, Permissions(await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", orgOwner)));

        await SetOrganizationStatusAsync(organization, "SUSPENDED");

        Assert.Equal(Reads, Permissions(await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", orgOwner)));
        var update = await db.SendAsync(HttpMethod.Put, $"/api/vehicles/{vehicleId}", orgOwner, new { specification = Specification() });
        Assert.Equal(422, (int)update.StatusCode);
        Assert.Equal("Vehicle.PartyNotActive", await ErrorCodeAsync(update));
        Assert.Equal("Vehicle.PartyNotActive", await ErrorCodeAsync(await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", orgOwner, new { status = "INACTIVE" })));
    }

    [SqlServerFact]
    public async Task Operators_get_read_permissions_only_and_platform_admins_get_no_party_permissions()
    {
        var owner = await db.SignUpAsync();
        var admin = await db.SignUpPlatformAdminAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var carrierOwner = await db.SignUpAsync();
        var carrier = await db.Inner.CreateOrganizationAsync(carrierOwner);
        var (dispatcher, _) = await db.Inner.AddMemberAsync(carrier, carrierOwner, "DISPATCHER");
        var agreementId = await GrantServiceContractAsync(vehicleId, owner, admin, carrier);

        var dispatcherView = await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", dispatcher);
        Assert.Equal("OPERATOR", dispatcherView.GetProperty("relation").GetString());
        Assert.Equal([VehicleRead, AgreementRead], Permissions(dispatcherView));

        // The carrier OWNER has AGREEMENT.MANAGE in its organization, but not vehicle-wide: it cannot create agreements...
        var carrierView = await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", carrierOwner);
        Assert.Equal(Reads, Permissions(carrierView));
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", carrierOwner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = dispatcher.Id, startDate = Today })).StatusCode);

        // ...while terminating its own agreement is authorized per agreement.
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements/{agreementId}/terminate", carrierOwner, new { reason = "Contract ended." });

        // PLATFORM_ADMIN reaches no one else's vehicle, and on its own vehicle holds exactly the individual permissions.
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", admin)).StatusCode);
        var adminVehicle = await db.RegisterVehicleAsync(admin);
        Assert.Equal(All, Permissions(await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{adminVehicle}", admin)));
    }

    [SqlServerFact]
    public async Task Permissions_follow_ownership_only_after_a_transfer_is_verified()
    {
        var seller = await db.SignUpAsync();
        var buyer = await db.SignUpAsync();
        var admin = await db.SignUpPlatformAdminAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(seller, admin);
        var transfer = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", seller,
            new { newOwnerType = "USER", newOwnerUserId = buyer.Id, transferDate = Today }, 201);

        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", buyer)).StatusCode);
        Assert.Equal(All, Permissions(await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", seller)));

        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{transfer.GetProperty("id").GetGuid()}/verify", admin);

        Assert.Equal(All, Permissions(await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", buyer)));
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", seller)).StatusCode);
    }

    /// <summary>
    /// For each caller, on a verified vehicle with a valid request per operation: a listed permission means the endpoint
    /// succeeds, a missing one means 403, or 422 <c>Vehicle.PartyNotActive</c> for an inactive managing organization.
    /// </summary>
    [SqlServerFact]
    public async Task Listed_permissions_match_what_the_endpoints_authorize()
    {
        foreach (var scenario in new[] { "owner", "manager", "dispatcher", "suspended-owner", "operator-owner" })
        {
            var (vehicleId, caller) = await ParityScenarioAsync(scenario);
            var permissions = Permissions(await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", caller));
            var operatorUser = await db.SignUpAsync();
            var transferee = await db.SignUpAsync();

            var checks = new (string Permission, HttpMethod Method, string Path, object? Body)[]
            {
                (VehicleRead, HttpMethod.Get, $"/api/vehicles/{vehicleId}/inspections", null),
                (DocumentRead, HttpMethod.Get, $"/api/vehicles/{vehicleId}/documents", null),
                (AgreementRead, HttpMethod.Get, $"/api/vehicles/{vehicleId}/operating-agreements", null),
                (VehicleManage, HttpMethod.Put, $"/api/vehicles/{vehicleId}", new { specification = Specification(7000m) }),
                (AgreementManage, HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today }),
                (OwnershipManage, HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", new { newOwnerType = "USER", newOwnerUserId = transferee.Id, transferDate = Today }),
            };

            foreach (var (permission, method, path, body) in checks)
            {
                var response = await db.SendAsync(method, path, caller, body);
                var status = (int)response.StatusCode;
                if (permissions.Contains(permission))
                {
                    Assert.True(status is >= 200 and < 300, $"{scenario}: {permission} is listed but {method} {path} returned {status} {await ErrorCodeAsync(response)}.");
                }
                else
                {
                    var denied = status == 403 || (status == 422 && await ErrorCodeAsync(response) == "Vehicle.PartyNotActive");
                    Assert.True(denied, $"{scenario}: {permission} is not listed but {method} {path} returned {status}.");
                }
            }
        }
    }

    private async Task<(Guid VehicleId, TestUser Caller)> ParityScenarioAsync(string scenario)
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var orgOwner = await db.SignUpAsync();
        var organization = await db.Inner.CreateOrganizationAsync(orgOwner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(orgOwner, admin, organization);
        switch (scenario)
        {
            case "owner":
                return (vehicleId, orgOwner);
            case "manager":
                return (vehicleId, (await db.Inner.AddMemberAsync(organization, orgOwner, "MANAGER")).User);
            case "dispatcher":
                return (vehicleId, (await db.Inner.AddMemberAsync(organization, orgOwner, "DISPATCHER")).User);
            case "suspended-owner":
                await SetOrganizationStatusAsync(organization, "SUSPENDED");
                return (vehicleId, orgOwner);
            case "operator-owner":
                var carrierOwner = await db.SignUpAsync();
                var carrier = await db.Inner.CreateOrganizationAsync(carrierOwner);
                await GrantServiceContractAsync(vehicleId, orgOwner, admin, carrier);
                return (vehicleId, carrierOwner);
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
        }
    }

    private async Task<Guid> GrantServiceContractAsync(Guid vehicleId, TestUser owner, TestUser admin, Guid operatorOrganization)
    {
        var agreement = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "ORGANIZATION", operatorOrganizationId = operatorOrganization, startDate = Today }, 201);
        var agreementId = agreement.GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements/{agreementId}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify", admin);
        return agreementId;
    }

    private Task<int> SetOrganizationStatusAsync(Guid organizationId, string status) =>
        db.ExecuteSqlAsync("UPDATE [organizations].[Organizations] SET Status = @status WHERE Id = @id", ("@status", status), ("@id", organizationId));

    private static string[] Permissions(JsonElement vehicle) =>
        [.. vehicle.GetProperty("permissions").EnumerateArray().Select(p => p.GetString() ?? string.Empty)];
}
