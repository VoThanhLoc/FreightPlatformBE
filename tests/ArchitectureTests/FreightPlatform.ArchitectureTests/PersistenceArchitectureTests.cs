using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreightPlatform.ArchitectureTests;

public sealed class PersistenceArchitectureTests
{
    private static IReadOnlyList<ProjectNode> Projects => SolutionScanner.Projects;

    [Fact]
    public void Scanner_sees_the_persistence_package_in_BuildingBlocks_Infrastructure()
    {
        var infrastructure = Assert.Single(Projects, p => p.Name == "BuildingBlocks.Infrastructure");

        Assert.Contains("Microsoft.EntityFrameworkCore.SqlServer", infrastructure.Packages);
    }

    [Fact]
    public void Domain_Application_and_Contracts_do_not_depend_on_EF_Core_or_SqlClient() =>
        AssertNoViolations(DependencyRules.InnerLayersMustNotDependOnPersistence(Projects));

    [Fact]
    public void Solution_has_no_central_or_misplaced_DbContext()
    {
        var assemblies = PersistenceRules.LoadProjectAssemblies(Projects);
        Assert.Contains(assemblies, a => a.GetName().Name == "BuildingBlocks.Infrastructure");

        var types = assemblies.SelectMany(a => a.GetTypes()).ToList();

        AssertNoViolations(PersistenceRules.DbContextsMustBeOwnedByModuleInfrastructure(types));
        AssertNoViolations(PersistenceRules.AtMostOneDbContextPerModule(types));
    }

    [Fact]
    public void BuildingBlocks_only_provides_an_abstract_module_DbContext()
    {
        Assert.True(typeof(ModuleDbContext).IsAbstract);
        Assert.Empty(PersistenceRules.DbContextsMustBeOwnedByModuleInfrastructure(typeof(ModuleDbContext).Assembly.GetTypes()));
    }

    // --- Rule verification with synthetic violations ---

    [Fact]
    public void Persistence_package_in_an_inner_layer_is_detected_directly_and_transitively()
    {
        List<ProjectNode> graph =
        [
            new("Shipments.Domain", "Shipments", Layer.Domain, [], false, ["Microsoft.EntityFrameworkCore"]),
            new("Shipments.Application", "Shipments", Layer.Application, ["Shipments.Domain"], false),
            new("Shipments.Contracts", "Shipments", Layer.Contracts, [], false, ["Microsoft.Data.SqlClient"]),
            new("Shipments.Infrastructure", "Shipments", Layer.Infrastructure, ["Shipments.Application"], false, ["Microsoft.EntityFrameworkCore.SqlServer"]),
        ];

        var violations = DependencyRules.InnerLayersMustNotDependOnPersistence(graph);

        Assert.Contains(violations, v => v.StartsWith("Shipments.Domain (Domain) must not reference", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.StartsWith("Shipments.Application", StringComparison.Ordinal) && v.Contains("via Shipments.Domain", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.StartsWith("Shipments.Contracts", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, v => v.StartsWith("Shipments.Infrastructure", StringComparison.Ordinal));
    }

    [Fact]
    public void A_concrete_DbContext_outside_module_infrastructure_is_detected()
    {
        var violations = PersistenceRules.DbContextsMustBeOwnedByModuleInfrastructure([typeof(CentralDbContext), typeof(AbstractContext), typeof(string)]);

        var violation = Assert.Single(violations);
        Assert.Contains(nameof(CentralDbContext), violation, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_DbContexts_in_one_assembly_are_detected()
    {
        var violations = PersistenceRules.AtMostOneDbContextPerModule([typeof(CentralDbContext), typeof(SecondDbContext)]);

        Assert.Single(violations);
    }

    private static void AssertNoViolations(IReadOnlyList<string> violations) =>
        Assert.True(violations.Count == 0, "Architecture violations:" + Environment.NewLine + string.Join(Environment.NewLine, violations));

    private sealed class CentralDbContext : DbContext;

    private sealed class SecondDbContext : DbContext;

    private abstract class AbstractContext : DbContext;
}
