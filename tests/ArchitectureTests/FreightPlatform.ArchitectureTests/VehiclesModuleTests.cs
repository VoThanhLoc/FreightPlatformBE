using System.Reflection;
using BuildingBlocks.Infrastructure.Persistence;
using Identity.Domain.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Vehicles.Application.Access;
using Vehicles.Infrastructure.Persistence;
using DomainRoles = Organizations.Domain.Roles.OrganizationRoleCodes;
using DomainStatus = Organizations.Domain.Organizations.OrganizationStatus;

namespace FreightPlatform.ArchitectureTests;

/// <summary>
/// Module isolation of Vehicles: Identity and Organizations are used only through their contracts (never their domain,
/// application, infrastructure or DbContexts), its DbContext maps only its own schema, and its HTTP surface is
/// authenticated, vehicle-scoped and keeps verification behind PLATFORM_ADMIN.
/// </summary>
public sealed class VehiclesModuleTests
{
    private static readonly string[] VehiclesProjects = ["Vehicles.Domain", "Vehicles.Application", "Vehicles.Infrastructure", "Vehicles.Contracts"];

    private static readonly string[] OtherModuleInternals =
    [
        "Identity.Domain", "Identity.Application", "Identity.Infrastructure",
        "Organizations.Domain", "Organizations.Application", "Organizations.Infrastructure",
    ];

    private static readonly string[] ForeignDbContexts =
    [
        "Identity.Infrastructure.Persistence.IdentityDbContext",
        "Organizations.Infrastructure.Persistence.OrganizationsDbContext",
    ];

    [Fact]
    public void Scanner_discovers_the_Vehicles_module_and_the_contracts_it_depends_on()
    {
        var projects = SolutionScanner.Projects;
        foreach (var name in VehiclesProjects)
        {
            Assert.Contains(projects, p => p.Name == name && p.Module == "Vehicles");
        }

        Assert.Contains(projects, p => p.Name == "Organizations.Contracts" && p.Layer == Layer.Contracts && p.References.Count == 0);
        Assert.Equal(["BuildingBlocks.Contracts"], Assert.Single(projects, p => p.Name == "Vehicles.Contracts").References);
    }

    [Fact]
    public void Vehicles_projects_reference_other_modules_only_through_their_contracts()
    {
        var projects = SolutionScanner.Projects.Where(p => p.Module == "Vehicles").ToList();

        Assert.All(projects, project => Assert.DoesNotContain(project.References, reference => OtherModuleInternals.Contains(reference)));
        var application = Assert.Single(projects, p => p.Name == "Vehicles.Application");
        Assert.Contains("Identity.Contracts", application.References);
        Assert.Contains("Organizations.Contracts", application.References);

        // No module references Vehicles internals; other modules (Drivers) may use Vehicles.Contracts only.
        Assert.All(SolutionScanner.Projects.Where(p => p.Module is not "Vehicles" and not ProjectModel.HostModule), project =>
            Assert.DoesNotContain(project.References, reference => reference.StartsWith("Vehicles.", StringComparison.Ordinal) && reference != "Vehicles.Contracts"));
    }

    [Fact]
    public void Vehicles_assemblies_do_not_load_other_module_internals_or_DbContexts()
    {
        var assemblies = PersistenceRules.LoadProjectAssemblies(SolutionScanner.Projects)
            .Where(a => VehiclesProjects.Contains(a.GetName().Name))
            .ToList();
        Assert.Equal(VehiclesProjects.Length, assemblies.Count);

        foreach (var assembly in assemblies)
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => OtherModuleInternals.Contains(reference.Name));
            Assert.DoesNotContain(
                assembly.GetTypes().SelectMany(t => t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SelectMany(c => c.GetParameters())),
                parameter => ForeignDbContexts.Contains(parameter.ParameterType.FullName));
        }
    }

    [Fact]
    public void VehiclesDbContext_maps_only_vehicles_entities_in_the_vehicles_schema()
    {
        var options = new DbContextOptionsBuilder<VehiclesDbContext>();
        SqlServerModuleOptions.Configure(options, "Server=unused;Database=unused", VehiclesDbContext.SchemaName);
        using var context = new VehiclesDbContext(options.Options);

        var entityTypes = context.Model.GetEntityTypes().ToList();

        Assert.Equal(10, entityTypes.Count);
        Assert.All(entityTypes, entity =>
        {
            Assert.StartsWith("Vehicles.Domain.", entity.ClrType.FullName, StringComparison.Ordinal);
            Assert.Equal(VehiclesDbContext.SchemaName, entity.GetSchema());
        });
        Assert.All(entityTypes.SelectMany(e => e.GetForeignKeys()), fk =>
            Assert.StartsWith("Vehicles.Domain.", fk.PrincipalEntityType.ClrType.FullName, StringComparison.Ordinal));
    }

    /// <summary>The role codes Vehicles maps to permissions are exactly the roles the Organizations module defines.</summary>
    [Fact]
    public void Organization_role_and_status_contracts_match_the_Organizations_domain()
    {
        Assert.Equal(DomainRoles.All, Organizations.Contracts.OrganizationRoleCodes.All);
        Assert.Equal(DomainRoles.All.Order(StringComparer.Ordinal), VehicleRolePolicy.Matrix.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(
            Enum.GetNames<DomainStatus>().Select(n => n.ToUpperInvariant()).Order(StringComparer.Ordinal),
            new[] { Organizations.Contracts.OrganizationStatusCodes.Active, Organizations.Contracts.OrganizationStatusCodes.Suspended, Organizations.Contracts.OrganizationStatusCodes.Closed }.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Inventory of the Vehicles HTTP surface: nothing is anonymous; platform verification is the only role-restricted
    /// controller (PLATFORM_ADMIN); every other action is scoped to <c>{vehicleId}</c> (checked by the use case) except
    /// the four caller-scoped listings and registration.
    /// </summary>
    [Fact]
    public void Vehicles_endpoints_are_authenticated_vehicle_scoped_and_verification_is_platform_only()
    {
        string[] unscoped = ["POST api/vehicles", "GET api/vehicles", "GET api/vehicle-types", "GET api/vehicle-operating-agreements"];
        var controllers = typeof(Freight.Api.Extensions.ResultHttpMapper).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(ControllerBase)) && t.Name.StartsWith("Vehicle", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(8, controllers.Count);

        var endpoints = new List<string>();
        foreach (var controller in controllers)
        {
            Assert.False(controller.IsDefined(typeof(AllowAnonymousAttribute), inherit: true), controller.Name);
            var roles = controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Select(a => a.Roles).Where(r => r is not null).ToList();
            var isVerification = controller.Name == "VehicleVerificationsController";
            Assert.Equal(isVerification ? [SystemRoles.PlatformAdmin] : [], roles);

            var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template;
            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (action.GetCustomAttribute<HttpMethodAttribute>() is not { } verb)
                {
                    continue;
                }

                Assert.False(action.IsDefined(typeof(AllowAnonymousAttribute), inherit: true), $"{controller.Name}.{action.Name}");
                var template = verb.Template?.StartsWith('/') == true
                    ? verb.Template.TrimStart('/')
                    : string.Join('/', new[] { prefix, verb.Template }.Where(s => !string.IsNullOrEmpty(s)));
                var endpoint = $"{verb.HttpMethods.Single()} {template}";
                endpoints.Add(endpoint);
                Assert.True(
                    unscoped.Contains(endpoint)
                    || template.StartsWith("api/vehicles/{vehicleId:guid}", StringComparison.Ordinal)
                    || (isVerification && template.StartsWith("api/platform/vehicle-verifications", StringComparison.Ordinal)),
                    $"{endpoint} is not scoped to a vehicle.");
            }
        }

        Assert.Equal(35, endpoints.Count);
        Assert.Equal(endpoints.Count, endpoints.Distinct().Count());
        Assert.All(unscoped, u => Assert.Contains(u, endpoints));
        Assert.DoesNotContain(endpoints, e => e.Contains("upload", StringComparison.OrdinalIgnoreCase));
    }
}
