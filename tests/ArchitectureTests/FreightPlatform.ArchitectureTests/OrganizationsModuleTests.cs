using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organizations.Infrastructure.Persistence;

namespace FreightPlatform.ArchitectureTests;

/// <summary>
/// Module isolation of Organizations: it may use Identity only through Identity.Contracts, never Identity's domain,
/// application, infrastructure or DbContext, and its own DbContext maps only its own schema.
/// </summary>
public sealed class OrganizationsModuleTests
{
    private static readonly string[] OrganizationsProjects = ["Organizations.Domain", "Organizations.Application", "Organizations.Infrastructure"];

    private static readonly string[] IdentityInternals = ["Identity.Domain", "Identity.Application", "Identity.Infrastructure"];

    [Fact]
    public void Scanner_discovers_the_Organizations_module_and_Identity_contracts()
    {
        var projects = SolutionScanner.Projects;
        foreach (var name in OrganizationsProjects)
        {
            Assert.Contains(projects, p => p.Name == name && p.Module == "Organizations");
        }

        Assert.Contains(projects, p => p.Name == "Identity.Contracts" && p.Layer == Layer.Contracts && p.References.Count == 0);
    }

    [Fact]
    public void Organizations_projects_reference_Identity_only_through_its_contracts()
    {
        var projects = SolutionScanner.Projects.Where(p => p.Module == "Organizations").ToList();

        Assert.All(projects, project =>
            Assert.DoesNotContain(project.References, reference => reference.StartsWith("Identity.", StringComparison.Ordinal) && reference != "Identity.Contracts"));
        Assert.Contains("Identity.Contracts", Assert.Single(projects, p => p.Name == "Organizations.Application").References);
    }

    [Fact]
    public void Organizations_assemblies_do_not_load_Identity_internals_or_IdentityDbContext()
    {
        var assemblies = PersistenceRules.LoadProjectAssemblies(SolutionScanner.Projects)
            .Where(a => OrganizationsProjects.Contains(a.GetName().Name))
            .ToList();
        Assert.Equal(OrganizationsProjects.Length, assemblies.Count);

        foreach (var assembly in assemblies)
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => IdentityInternals.Contains(reference.Name));
            Assert.DoesNotContain(
                assembly.GetTypes().SelectMany(t => t.GetConstructors().SelectMany(c => c.GetParameters())),
                parameter => parameter.ParameterType.FullName == "Identity.Infrastructure.Persistence.IdentityDbContext");
        }
    }

    /// <summary>
    /// Inventory of the Organizations HTTP surface: no action is anonymous (the host requires authentication by default),
    /// and every action except the five listed is scoped to <c>{organizationId}</c>, whose membership the use case checks.
    /// The organization directory is scoped to a <c>vehicleId</c> instead (LookupContextAuthorizer, covered by its own tests).
    /// </summary>
    [Fact]
    public void Organizations_endpoints_are_authenticated_and_organization_scoped()
    {
        string[] unscoped = ["POST api/organizations", "GET api/organizations", "POST api/organization-invitations/accept", "POST api/organization-invitations/reject", "GET api/organization-directory"];
        var controllers = typeof(Freight.Api.Extensions.ResultHttpMapper).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Microsoft.AspNetCore.Mvc.ControllerBase)) && t.Name.StartsWith("Organization", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(6, controllers.Count);

        var endpoints = new List<string>();
        foreach (var controller in controllers)
        {
            Assert.False(controller.IsDefined(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), inherit: true), controller.Name);
            var prefix = controller.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.RouteAttribute), inherit: true)
                .Cast<Microsoft.AspNetCore.Mvc.RouteAttribute>().SingleOrDefault()?.Template;
            foreach (var action in controller.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
            {
                var verb = action.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute), inherit: true)
                    .Cast<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().SingleOrDefault();
                if (verb is null)
                {
                    continue;
                }

                Assert.False(action.IsDefined(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), inherit: true), $"{controller.Name}.{action.Name}");
                var template = string.Join('/', new[] { prefix, verb.Template }.Where(s => !string.IsNullOrEmpty(s)));
                var endpoint = $"{verb.HttpMethods.Single()} {template}";
                endpoints.Add(endpoint);
                Assert.True(
                    unscoped.Contains(endpoint) || template.StartsWith("api/organizations/{organizationId:guid}", StringComparison.Ordinal),
                    $"{endpoint} is not scoped to an organization.");
            }
        }

        Assert.Equal(28, endpoints.Count);
        Assert.Equal(endpoints.Count, endpoints.Distinct().Count());
        Assert.All(unscoped, u => Assert.Contains(u, endpoints));
    }

    [Fact]
    public void OrganizationsDbContext_maps_only_organizations_entities_in_the_organizations_schema()
    {
        var options = new DbContextOptionsBuilder<OrganizationsDbContext>();
        SqlServerModuleOptions.Configure(options, "Server=unused;Database=unused", OrganizationsDbContext.SchemaName);
        using var context = new OrganizationsDbContext(options.Options);

        var entityTypes = context.Model.GetEntityTypes().ToList();

        Assert.NotEmpty(entityTypes);
        Assert.All(entityTypes, entity =>
        {
            Assert.StartsWith("Organizations.Domain.", entity.ClrType.FullName, StringComparison.Ordinal);
            Assert.Equal(OrganizationsDbContext.SchemaName, entity.GetSchema());
        });
        Assert.All(entityTypes.SelectMany(e => e.GetForeignKeys()), fk =>
            Assert.StartsWith("Organizations.Domain.", fk.PrincipalEntityType.ClrType.FullName, StringComparison.Ordinal));
    }
}
