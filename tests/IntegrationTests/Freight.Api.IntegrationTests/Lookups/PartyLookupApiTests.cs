using System.Net.Http.Json;
using System.Text.Json;
using Freight.Api.IntegrationTests.Drivers;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Lookups;

/// <summary>
/// The party lookups over HTTP and real SQL Server: <c>GET /api/identity/user-lookup</c> and
/// <c>GET /api/organization-directory</c>. Scoped authorization through the owning modules, minimal responses, no
/// enumeration of suspended accounts, and create-time validation that stays authoritative.
/// </summary>
public sealed class PartyLookupApiTests(DriversDatabaseFixture db) : IClassFixture<DriversDatabaseFixture>
{
    private static readonly string Today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    // ---- USER lookup ----

    [SqlServerFact]
    public async Task An_active_user_is_found_by_exact_email_with_only_id_and_full_name()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var target = await db.SignUpAsync();

        var json = await db.SendOkAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, email: $"  {target.Email.ToUpperInvariant()} "), owner);

        Assert.Equal(target.Id, json.GetProperty("id").GetGuid());
        Assert.Equal("Org Test User", json.GetProperty("fullName").GetString());
        Assert.Equal(["fullName", "id"], PropertyNames(json));
    }

    [SqlServerFact]
    public async Task An_active_user_is_found_by_E164_phone_number()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var phone = $"+8490{Random.Shared.Next(1_000_000, 9_999_999)}";
        var target = await RegisterWithPhoneAsync(phone, "Phone Person");

        var json = await db.SendOkAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, phone: $"{phone[..3]} {phone[3..6]} {phone[6..]}"), owner);
        Assert.Equal((target, "Phone Person"), (json.GetProperty("id").GetGuid(), json.GetProperty("fullName").GetString()));

        // National format is not accepted (E.164 only), and an unencoded '+' arrives as a space: both are format errors.
        var national = await db.SendAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, phone: "0" + phone[3..]), owner);
        Assert.Equal((400, "User.LookupIdentifierInvalid"), ((int)national.StatusCode, await ErrorCodeAsync(national)));
        var unencoded = await db.SendAsync(HttpMethod.Get, $"/api/identity/user-lookup?vehicleId={vehicleId}&phoneNumber={phone}", owner);
        Assert.Equal((400, "User.LookupIdentifierInvalid"), ((int)unencoded.StatusCode, await ErrorCodeAsync(unencoded)));
    }

    [SqlServerFact]
    public async Task Unknown_and_suspended_users_get_indistinguishable_404s()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var suspended = await db.SignUpAsync();
        await db.ExecuteSqlAsync("UPDATE [identity].[Users] SET Status = 'Suspended' WHERE Id = @id", ("@id", suspended.Id));

        var unknownResponse = await db.SendAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, email: $"nobody.{Guid.NewGuid():N}@example.com"), owner);
        var suspendedResponse = await db.SendAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, email: suspended.Email), owner);

        var unknown = await ProblemResponse.ReadAsync(unknownResponse);
        var hidden = await ProblemResponse.ReadAsync(suspendedResponse);
        unknown.AssertStandardShape(404, "/api/identity/user-lookup");
        hidden.AssertStandardShape(404, "/api/identity/user-lookup");
        foreach (var property in new[] { "type", "title", "detail", "errorCode" })
        {
            Assert.Equal(unknown.String(property), hidden.String(property));
        }

        Assert.Equal("User.NotFound", hidden.String("errorCode"));
        Assert.Equal(PropertyNames(unknown.Json), PropertyNames(hidden.Json));
    }

    [SqlServerFact]
    public async Task User_lookup_requests_are_validated_before_and_after_authorization()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var stranger = await db.SignUpAsync();
        var email = (await db.SignUpAsync()).Email;

        // Transport validation (400 ValidationProblemDetails) comes first, for any caller.
        foreach (var url in new[]
        {
            UserLookup(vehicleId: vehicleId),
            UserLookup(vehicleId: vehicleId, email: email, phone: "+84901234567"),
            UserLookup(email: email),
            UserLookup(vehicleId: vehicleId, organizationId: Guid.NewGuid(), email: email),
            UserLookup(vehicleId: vehicleId, email: new string('a', 243) + "@example.com"),
            UserLookup(vehicleId: vehicleId, phone: "+" + new string('8', 32)),
            $"/api/identity/user-lookup?vehicleId=not-a-guid&email={Uri.EscapeDataString(email)}",
        })
        {
            var response = await db.SendAsync(HttpMethod.Get, url, stranger);
            var problem = await ProblemResponse.ReadAsync(response);
            Assert.True(400 == (int)response.StatusCode, $"{url}: {problem.Body}");
            Assert.True(problem.Has("errors"), url);
        }

        // The identifier format is checked only after authorization: a caller without access learns nothing from it.
        var unauthorized = await db.SendAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, email: "not-an-email"), stranger);
        Assert.Equal((404, "Vehicle.NotFound"), ((int)unauthorized.StatusCode, await ErrorCodeAsync(unauthorized)));
        var invalid = await db.SendAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, email: "not-an-email"), owner);
        Assert.Equal((400, "User.LookupIdentifierInvalid"), ((int)invalid.StatusCode, await ErrorCodeAsync(invalid)));
    }

    // ---- ORGANIZATION directory ----

    [SqlServerFact]
    public async Task Active_organizations_are_found_by_code_prefix_or_name_by_a_non_member()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var token = Token();
        var creator = await db.SignUpAsync();
        var byCode = await CreateOrganizationAsync(creator, $"{token}-A1", "Alpha Haulage", "TRANSPORT_COMPANY");
        var byName = await CreateOrganizationAsync(creator, $"ZZ{Token()}", $"Beta {token} Logistics", "SHIPPER");

        var codeSearch = await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, $"  {token.ToLowerInvariant()}-a "), owner);
        Assert.Equal([byCode], Ids(codeSearch));
        var item = codeSearch.GetProperty("items")[0];
        Assert.Equal(["id", "organizationCode", "organizationName", "organizationType"], PropertyNames(item));
        Assert.Equal(($"{token}-A1", "Alpha Haulage", "TRANSPORT_COMPANY"), (item.GetProperty("organizationCode").GetString(), item.GetProperty("organizationName").GetString(), item.GetProperty("organizationType").GetString()));
        Assert.Equal(["items", "page", "pageSize", "totalCount", "totalPages"], PropertyNames(codeSearch));

        var nameSearch = await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, token.ToLowerInvariant()), owner);
        Assert.Equal(new[] { byCode, byName }.Order(), Ids(nameSearch).Order());

        // A code matches only as a prefix.
        Assert.Empty(Ids(await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, "A1"), owner)).Intersect([byCode]));
    }

    [SqlServerFact]
    public async Task Suspended_and_closed_organizations_are_not_listed()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var token = Token();
        var creator = await db.SignUpAsync();
        var active = await CreateOrganizationAsync(creator, $"{token}-1", "Active Co", "OTHER");
        var suspended = await CreateOrganizationAsync(creator, $"{token}-2", "Suspended Co", "OTHER");
        var closed = await CreateOrganizationAsync(creator, $"{token}-3", "Closed Co", "OTHER");
        await SetOrganizationStatusAsync(suspended, "SUSPENDED");
        await SetOrganizationStatusAsync(closed, "CLOSED");

        Assert.Equal([active], Ids(await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, token), owner)));
    }

    [SqlServerFact]
    public async Task The_directory_pages_by_name_filters_by_type_and_validates_its_input()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var token = Token();
        var creator = await db.SignUpAsync();
        var c = await CreateOrganizationAsync(creator, $"{token}-C", "Gamma Freight", "TRANSPORT_COMPANY");
        var a = await CreateOrganizationAsync(creator, $"{token}-A", "Alpha Freight", "TRANSPORT_COMPANY");
        var b = await CreateOrganizationAsync(creator, $"{token}-B", "Beta Freight", "SHIPPER");

        var first = await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, token, pageSize: 2), owner);
        Assert.Equal([a, b], Ids(first));
        Assert.Equal((1, 2, 3, 2), (first.GetProperty("page").GetInt32(), first.GetProperty("pageSize").GetInt32(), first.GetProperty("totalCount").GetInt32(), first.GetProperty("totalPages").GetInt32()));
        Assert.Equal([c], Ids(await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, token, page: 2, pageSize: 2), owner)));
        Assert.Equal(20, (await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, token), owner)).GetProperty("pageSize").GetInt32());
        Assert.Equal([b], Ids(await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, token, type: "shipper"), owner)));

        foreach (var (url, code) in new[]
        {
            (Directory(vehicleId, token, pageSize: 21), "Paging.Invalid"),
            (Directory(vehicleId, token, page: 0), "Paging.Invalid"),
            (Directory(vehicleId, " x "), "OrganizationDirectory.SearchInvalid"),
            (Directory(vehicleId, new string('x', 101)), "OrganizationDirectory.SearchInvalid"),
            ($"/api/organization-directory?vehicleId={vehicleId}", "OrganizationDirectory.SearchInvalid"),
            (Directory(vehicleId, token, type: "CARRIER"), "Organization.TypeInvalid"),
        })
        {
            var response = await db.SendAsync(HttpMethod.Get, url, owner);
            Assert.Equal((400, code), ((int)response.StatusCode, await ErrorCodeAsync(response)));
        }

        var noVehicle = await ProblemResponse.ReadAsync(await db.SendAsync(HttpMethod.Get, $"/api/organization-directory?search={token}", owner));
        Assert.Equal(400, (int)noVehicle.Response.StatusCode);
        Assert.True(noVehicle.Has("errors"));
    }

    // ---- Authorization ----

    [SqlServerFact]
    public async Task Vehicle_context_allows_only_callers_who_may_manage_its_agreements()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var organization = await db.CreateOrganizationAsync(owner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin, organization);
        var (orgAdmin, _) = await db.AddMemberAsync(organization, owner, "ADMIN");
        var (manager, _) = await db.AddMemberAsync(organization, owner, "MANAGER");
        var (dispatcher, _) = await db.AddMemberAsync(organization, owner, "DISPATCHER");
        var (personalOwner, personalVehicle) = await PersonalOwnerAsync();
        var stranger = await db.SignUpAsync();
        var target = await db.SignUpAsync();
        var token = Token();
        await CreateOrganizationAsync(stranger, $"{token}-AUTH", "Auth Test Co", "OTHER");

        foreach (var (caller, vehicle, status, code) in new (TestUser?, Guid, int, string?)[]
        {
            (owner, vehicleId, 200, null),
            (orgAdmin, vehicleId, 200, null),
            (personalOwner, personalVehicle, 200, null),
            (manager, vehicleId, 403, "Vehicle.Forbidden"),
            (dispatcher, vehicleId, 403, "Vehicle.Forbidden"),
            (stranger, vehicleId, 404, "Vehicle.NotFound"),
            (admin, vehicleId, 404, "Vehicle.NotFound"),
            (owner, Guid.NewGuid(), 404, "Vehicle.NotFound"),
            (null, vehicleId, 401, null),
        })
        {
            foreach (var url in new[] { UserLookup(vehicleId: vehicle, email: target.Email), Directory(vehicle, token) })
            {
                var response = await db.SendAsync(HttpMethod.Get, url, caller);
                Assert.True(status == (int)response.StatusCode, $"{caller?.Email ?? "anonymous"} {url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
                Assert.Equal(code, await ErrorCodeAsync(response));
            }
        }

        // An inactive managing organization keeps the existing 422.
        await SetOrganizationStatusAsync(organization, "SUSPENDED");
        foreach (var url in new[] { UserLookup(vehicleId: vehicleId, email: target.Email), Directory(vehicleId, token) })
        {
            var response = await db.SendAsync(HttpMethod.Get, url, owner);
            Assert.Equal((422, "Vehicle.PartyNotActive"), ((int)response.StatusCode, await ErrorCodeAsync(response)));
        }
    }

    [SqlServerFact]
    public async Task Organization_context_allows_only_callers_who_may_manage_its_driver_affiliations()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var organization = await db.CreateOrganizationAsync(owner);
        var (orgAdmin, _) = await db.AddMemberAsync(organization, owner, "ADMIN");
        var (manager, _) = await db.AddMemberAsync(organization, owner, "MANAGER");
        var (driverMember, _) = await db.AddMemberAsync(organization, owner, "DRIVER");
        var stranger = await db.SignUpAsync();
        var target = await db.SignUpAsync();

        foreach (var (caller, organizationId, status, code) in new (TestUser?, Guid, int, string?)[]
        {
            (owner, organization, 200, null),
            (orgAdmin, organization, 200, null),
            (manager, organization, 403, "Organization.Forbidden"),
            (driverMember, organization, 403, "Organization.Forbidden"),
            (stranger, organization, 404, "Organization.NotFound"),
            (admin, organization, 404, "Organization.NotFound"),
            (owner, Guid.NewGuid(), 404, "Organization.NotFound"),
            (null, organization, 401, null),
        })
        {
            var response = await db.SendAsync(HttpMethod.Get, UserLookup(organizationId: organizationId, email: target.Email), caller);
            Assert.True(status == (int)response.StatusCode, $"{caller?.Email ?? "anonymous"}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            Assert.Equal(code, await ErrorCodeAsync(response));
        }

        await SetOrganizationStatusAsync(organization, "SUSPENDED");
        var suspended = await db.SendAsync(HttpMethod.Get, UserLookup(organizationId: organization, email: target.Email), owner);
        Assert.Equal((422, "Organization.NotActive"), ((int)suspended.StatusCode, await ErrorCodeAsync(suspended)));

        // The directory serves agreements only: an organization context is not accepted there.
        var directory = await db.SendAsync(HttpMethod.Get, $"/api/organization-directory?organizationId={organization}&search=ab", orgAdmin);
        Assert.Equal(400, (int)directory.StatusCode);
    }

    // ---- Create-time validation stays authoritative ----

    [SqlServerFact]
    public async Task Agreements_can_be_created_with_a_looked_up_user_until_that_user_is_suspended()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var target = await db.SignUpAsync();
        var found = await db.SendOkAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, email: target.Email), owner);
        var operatorId = found.GetProperty("id").GetGuid();

        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner, Agreement("SERVICE_CONTRACT", "USER", operatorId), 201);

        await db.ExecuteSqlAsync("UPDATE [identity].[Users] SET Status = 'Suspended' WHERE Id = @id", ("@id", operatorId));
        var rejected = await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner, Agreement("SERVICE_CONTRACT", "USER", operatorId));
        Assert.Equal((400, "Party.NotFound"), ((int)rejected.StatusCode, await ErrorCodeAsync(rejected)));
    }

    [SqlServerFact]
    public async Task Agreements_can_be_created_with_a_directory_organization_until_it_becomes_inactive()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var token = Token();
        var carrier = await CreateOrganizationAsync(await db.SignUpAsync(), $"{token}-CARRIER", "Carrier Co", "TRANSPORT_COMPANY");
        var found = await db.SendOkAsync(HttpMethod.Get, Directory(vehicleId, token), owner);
        var operatorId = Assert.Single(Ids(found));
        Assert.Equal(carrier, operatorId);

        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner, Agreement("SERVICE_CONTRACT", "ORGANIZATION", operatorId), 201);

        foreach (var status in new[] { "SUSPENDED", "CLOSED" })
        {
            await SetOrganizationStatusAsync(operatorId, status);
            var rejected = await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner, Agreement("SERVICE_CONTRACT", "ORGANIZATION", operatorId));
            Assert.Equal((400, "Party.NotFound"), ((int)rejected.StatusCode, await ErrorCodeAsync(rejected)));
        }
    }

    [SqlServerFact]
    public async Task Driver_affiliation_uses_the_same_user_lookup_and_keeps_its_own_rules()
    {
        var owner = await db.SignUpAsync();
        var organization = await db.CreateOrganizationAsync(owner);
        var (driverUser, _) = await db.AddMemberAsync(organization, owner, "DRIVER");
        await db.CreateDriverAsync(driverUser);
        var outsider = await db.SignUpAsync();

        var found = await db.SendOkAsync(HttpMethod.Get, UserLookup(organizationId: organization, email: driverUser.Email), owner);
        Assert.Equal(driverUser.Id, found.GetProperty("id").GetGuid());
        await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{organization}/driver-affiliations", owner, new { driverUserId = found.GetProperty("id").GetGuid(), affiliationType = "EMPLOYEE" }, 201);

        // The lookup finds any active user; affiliation still requires a DRIVER member with a driver profile.
        var outsiderFound = await db.SendOkAsync(HttpMethod.Get, UserLookup(organizationId: organization, email: outsider.Email), owner);
        var refused = await db.SendAsync(HttpMethod.Post, $"/api/organizations/{organization}/driver-affiliations", owner, new { driverUserId = outsiderFound.GetProperty("id").GetGuid(), affiliationType = "EMPLOYEE" });
        Assert.Equal((422, "Affiliation.RequiresDriverMember"), ((int)refused.StatusCode, await ErrorCodeAsync(refused)));
    }

    [SqlServerFact]
    public async Task Lookups_never_log_the_identifiers_or_search_text()
    {
        var (owner, vehicleId) = await PersonalOwnerAsync();
        var email = $"secret.{Guid.NewGuid():N}@example.com";
        var phone = $"+8491{Random.Shared.Next(1_000_000, 9_999_999)}";
        var search = $"Q{Guid.NewGuid():N}"[..20];

        await db.SendAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, email: email), owner);
        await db.SendAsync(HttpMethod.Get, UserLookup(vehicleId: vehicleId, phone: phone), owner);
        await db.SendAsync(HttpMethod.Get, Directory(vehicleId, search), owner);

        var logs = db.Factory.Logs.Entries.Select(e => e.Message + e.Exception).ToList();
        Assert.DoesNotContain(logs, m => m.Contains(email, StringComparison.OrdinalIgnoreCase) || m.Contains(phone[1..], StringComparison.Ordinal) || m.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    // ---- Helpers ----

    private static string UserLookup(Guid? vehicleId = null, Guid? organizationId = null, string? email = null, string? phone = null) =>
        Query("/api/identity/user-lookup", ("vehicleId", vehicleId?.ToString()), ("organizationId", organizationId?.ToString()), ("email", email), ("phoneNumber", phone));

    private static string Directory(Guid vehicleId, string search, string? type = null, int? page = null, int? pageSize = null) =>
        Query("/api/organization-directory", ("vehicleId", vehicleId.ToString()), ("search", search), ("type", type), ("page", page?.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("pageSize", pageSize?.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static string Query(string path, params (string Name, string? Value)[] parameters) =>
        path + "?" + string.Join('&', parameters.Where(p => p.Value is not null).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value ?? string.Empty)}"));

    private static object Agreement(string type, string operatorType, Guid operatorId) => new
    {
        agreementType = type,
        operatorType,
        operatorUserId = operatorType == "USER" ? operatorId : (Guid?)null,
        operatorOrganizationId = operatorType == "ORGANIZATION" ? operatorId : (Guid?)null,
        startDate = Today,
    };

    /// <summary>A unique, upper-case code fragment, so concurrent tests never see each other's organizations.</summary>
    private static string Token() => $"T{Guid.NewGuid():N}"[..10].ToUpperInvariant();

    private static List<string> PropertyNames(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    private static List<Guid> Ids(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())];

    /// <summary>A new user with a personal vehicle whose ownership a platform operator verified.</summary>
    private async Task<(TestUser Owner, Guid VehicleId)> PersonalOwnerAsync()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        return (owner, await db.RegisterVerifiedVehicleAsync(owner, admin));
    }

    private async Task<Guid> CreateOrganizationAsync(TestUser creator, string code, string name, string type) =>
        (await db.SendOkAsync(HttpMethod.Post, "/api/organizations", creator, new { organizationCode = code, organizationName = name, organizationType = type, taxCode = "0312345678", email = "contact@example.com", phoneNumber = "+84281234567" }, 201))
            .GetProperty("id").GetGuid();

    private Task<int> SetOrganizationStatusAsync(Guid organizationId, string status) =>
        db.ExecuteSqlAsync("UPDATE [organizations].[Organizations] SET Status = @status WHERE Id = @id", ("@status", status), ("@id", organizationId));

    private async Task<Guid> RegisterWithPhoneAsync(string phone, string fullName)
    {
        var response = await db.Factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { phoneNumber = phone, password = Identity.AuthFlowTests.Password, confirmPassword = Identity.AuthFlowTests.Password, fullName });
        Assert.Equal(201, (int)response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
