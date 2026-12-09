using Freight.Api.Extensions;

namespace FreightPlatform.ArchitectureTests;

/// <summary>Applies every rule to the real projects under <c>src</c>.</summary>
public sealed class SolutionArchitectureTests
{
    private static IReadOnlyList<ProjectNode> Projects => SolutionScanner.Projects;

    [Fact]
    public void Scanner_discovers_the_existing_projects()
    {
        var names = Projects.Select(p => p.Name).ToList();

        Assert.Contains("Freight.Api", names);
        Assert.Contains("BuildingBlocks.Domain", names);
        Assert.Contains("BuildingBlocks.Application", names);
        Assert.Contains("BuildingBlocks.Infrastructure", names);
        Assert.Contains("BuildingBlocks.Contracts", names);
        Assert.Contains(Projects, p => p.Name == "Freight.Api" && p.UsesAspNetCoreDirectly);
    }

    [Fact]
    public void Every_project_is_classified() => AssertNoViolations(DependencyRules.ProjectsMustBeClassified(Projects));

    [Fact]
    public void Layers_reference_only_allowed_layers() => AssertNoViolations(DependencyRules.LayersMustOnlyReferenceAllowedLayers(Projects));

    [Fact]
    public void Cross_module_references_target_contracts_only() => AssertNoViolations(DependencyRules.CrossModuleReferencesMustTargetContracts(Projects));

    [Fact]
    public void BuildingBlocks_do_not_reference_modules() => AssertNoViolations(DependencyRules.BuildingBlocksMustNotReferenceModules(Projects));

    [Fact]
    public void Nothing_references_the_host() => AssertNoViolations(DependencyRules.NothingMayReferenceTheHost(Projects));

    [Fact]
    public void Domain_Application_and_Contracts_do_not_depend_on_AspNetCore() => AssertNoViolations(DependencyRules.InnerLayersMustNotDependOnAspNetCore(Projects));

    [Fact]
    public void Project_graph_is_acyclic() => AssertNoViolations(DependencyRules.ProjectGraphMustBeAcyclic(Projects));

    [Fact]
    public void Module_graph_is_acyclic() => AssertNoViolations(DependencyRules.ModuleGraphMustBeAcyclic(Projects));

    [Fact]
    public void Api_controllers_do_not_depend_on_infrastructure() =>
        AssertNoViolations(ControllerRules.ControllersMustNotDependOn(
            typeof(ResultHttpMapper).Assembly.GetTypes(),
            ControllerRules.IsInfrastructureType));

    private static void AssertNoViolations(IReadOnlyList<string> violations) =>
        Assert.True(violations.Count == 0, "Architecture violations:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
}
