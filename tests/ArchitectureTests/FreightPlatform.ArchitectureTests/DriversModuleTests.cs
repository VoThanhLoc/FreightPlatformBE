using System.Reflection;
using BuildingBlocks.Infrastructure.Persistence;
using Drivers.Application.Access;
using Drivers.Infrastructure.Persistence;
using Identity.Domain.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using DomainRoles = Organizations.Domain.Roles.OrganizationRoleCodes;

namespace FreightPlatform.ArchitectureTests;

/// <summary>
/// Module isolation of Drivers: Identity, Organizations and Vehicles are used only through their contracts (never their
/// domain, application, infrastructure or DbContexts), its DbContext maps only its own schema, and its HTTP surface is
/// authenticated, driver/organization-scoped and keeps verification behind PLATFORM_ADMIN.
/// </summary>
public sealed class DriversModuleTests
{
    private static readonly string[] DriversProjects = ["Drivers.Domain", "Drivers.Application", "Drivers.Infrastructure", "Drivers.Contracts"];

    private static readonly string[] OtherModuleInternals =
    [
        "Identity.Domain", "Identity.Application", "Identity.Infrastructure",
        "Organizations.Domain", "Organizations.Application", "Organizations.Infrastructure",
        "Vehicles.Domain", "Vehicles.Application", "Vehicles.Infrastructure",
    ];

    private static readonly string[] ForeignDbContexts =
    [
        "Identity.Infrastructure.Persistence.IdentityDbContext",
        "Organizations.Infrastructure.Persistence.OrganizationsDbContext",
        "Vehicles.Infrastructure.Persistence.VehiclesDbContext",
    ];

    [Fact]
    public void Scanner_discovers_the_Drivers_module_and_its_contracts_depend_only_on_building_blocks()
    {
        var projects = SolutionScanner.Projects;
        foreach (var name in DriversProjects)
        {
            Assert.Contains(projects, p => p.Name == name && p.Module == "Drivers");
        }

        Assert.Equal(["BuildingBlocks.Contracts"], Assert.Single(projects, p => p.Name == "Drivers.Contracts").References);
    }

    [Fact]
    public void Drivers_projects_reference_other_modules_only_through_their_contracts()
    {
        var projects = SolutionScanner.Projects.Where(p => p.Module == "Drivers").ToList();

        Assert.All(projects, project => Assert.DoesNotContain(project.References, reference => OtherModuleInternals.Contains(reference)));
        var application = Assert.Single(projects, p => p.Name == "Drivers.Application");
        Assert.Contains("Identity.Contracts", application.References);
        Assert.Contains("Organizations.Contracts", application.References);
        Assert.Contains("Vehicles.Contracts", application.References);

        // No other module depends on Drivers internals (nothing depends on Drivers yet except the host).
        Assert.All(SolutionScanner.Projects.Where(p => p.Module is not "Drivers" and not ProjectModel.HostModule), project =>
            Assert.DoesNotContain(project.References, reference => reference.StartsWith("Drivers.", StringComparison.Ordinal) && reference != "Drivers.Contracts"));
    }

    [Fact]
    public void Drivers_assemblies_do_not_load_other_module_internals_or_DbContexts()
    {
        var assemblies = PersistenceRules.LoadProjectAssemblies(SolutionScanner.Projects)
            .Where(a => DriversProjects.Contains(a.GetName().Name))
            .ToList();
        Assert.Equal(DriversProjects.Length, assemblies.Count);

        foreach (var assembly in assemblies)
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => OtherModuleInternals.Contains(reference.Name));
            Assert.DoesNotContain(
                assembly.GetTypes().SelectMany(t => t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SelectMany(c => c.GetParameters())),
                parameter => ForeignDbContexts.Contains(parameter.ParameterType.FullName));
        }
    }

    [Fact]
    public void DriversDbContext_maps_only_drivers_entities_in_the_drivers_schema()
    {
        var options = new DbContextOptionsBuilder<DriversDbContext>();
        SqlServerModuleOptions.Configure(options, "Server=unused;Database=unused", DriversDbContext.SchemaName);
        using var context = new DriversDbContext(options.Options);

        var entityTypes = context.Model.GetEntityTypes().ToList();

        Assert.Equal(9, entityTypes.Count);
        Assert.All(entityTypes, entity =>
        {
            Assert.StartsWith("Drivers.Domain.", entity.ClrType.FullName, StringComparison.Ordinal);
            Assert.Equal(DriversDbContext.SchemaName, entity.GetSchema());
        });
        Assert.All(entityTypes.SelectMany(e => e.GetForeignKeys()), fk =>
            Assert.StartsWith("Drivers.Domain.", fk.PrincipalEntityType.ClrType.FullName, StringComparison.Ordinal));
    }

    [Fact]
    public void Driver_role_matrix_covers_exactly_the_Organizations_roles()
    {
        Assert.Equal(DomainRoles.All.Order(StringComparer.Ordinal), DriverRolePolicy.Matrix.Keys.Order(StringComparer.Ordinal));
        Assert.All(DriverRolePolicy.Matrix.Values.SelectMany(p => p), permission => Assert.Contains(permission, DriverPermissions.All));
    }

    /// <summary>
    /// Inventory of the Drivers HTTP surface: nothing is anonymous; platform verification is the only role-restricted
    /// controller (PLATFORM_ADMIN); every other action is scoped to the caller's own profile (<c>me</c>), a
    /// <c>{driverId}</c>, an <c>{organizationId}</c> or an <c>{assignmentId}</c> (checked by the use case), except the
    /// caller-scoped listings, assignment creation and the licence-class catalogue.
    /// </summary>
    [Fact]
    public void Drivers_endpoints_are_authenticated_scoped_and_verification_is_platform_only()
    {
        string[] unscoped = ["GET api/drivers", "GET api/license-classes", "POST api/driver-assignments", "GET api/driver-assignments"];
        string[] scopes =
        [
            "api/drivers/me", "api/drivers/{driverId:guid}", "api/organizations/{organizationId:guid}/driver-affiliations",
            "api/driver-assignments/{assignmentId:guid}",
        ];
        var controllers = typeof(Freight.Api.Extensions.ResultHttpMapper).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(ControllerBase)) && (t.Name.StartsWith("Driver", StringComparison.Ordinal) || t.Name == "LicenseClassesController"))
            .ToList();
        Assert.Equal(8, controllers.Count);

        var endpoints = new List<string>();
        foreach (var controller in controllers)
        {
            Assert.False(controller.IsDefined(typeof(AllowAnonymousAttribute), inherit: true), controller.Name);
            var roles = controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Select(a => a.Roles).Where(r => r is not null).ToList();
            var isVerification = controller.Name == "DriverVerificationsController";
            Assert.Equal(isVerification ? [SystemRoles.PlatformAdmin] : [], roles);

            var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template;
            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (action.GetCustomAttribute<HttpMethodAttribute>() is not { } verb)
                {
                    continue;
                }

                Assert.False(action.IsDefined(typeof(AllowAnonymousAttribute), inherit: true), $"{controller.Name}.{action.Name}");
                var template = string.Join('/', new[] { prefix, verb.Template }.Where(s => !string.IsNullOrEmpty(s)));
                var endpoint = $"{verb.HttpMethods.Single()} {template}";
                endpoints.Add(endpoint);
                Assert.True(
                    unscoped.Contains(endpoint)
                    || scopes.Any(scope => template.StartsWith(scope, StringComparison.Ordinal))
                    || (isVerification && template.StartsWith("api/platform/driver-verifications", StringComparison.Ordinal)),
                    $"{endpoint} is not scoped.");
            }
        }

        Assert.Equal(34, endpoints.Count);
        Assert.Equal(endpoints.Count, endpoints.Distinct().Count());
        Assert.All(unscoped, u => Assert.Contains(u, endpoints));
        Assert.DoesNotContain(endpoints, e => e.Contains("upload", StringComparison.OrdinalIgnoreCase));
    }
}
