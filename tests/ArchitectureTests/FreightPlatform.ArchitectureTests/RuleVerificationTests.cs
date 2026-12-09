using Microsoft.AspNetCore.Mvc;

namespace FreightPlatform.ArchitectureTests;

/// <summary>
/// Proves each rule detects violations, using synthetic graphs with two hypothetical modules. Without these tests the
/// solution-level rules could pass vacuously while no business modules or controllers exist.
/// </summary>
public sealed class RuleVerificationTests
{
    private static ProjectNode Bb(Layer layer, params string[] references) =>
        new($"BuildingBlocks.{layer}", ProjectModel.BuildingBlocksModule, layer, references, false);

    private static ProjectNode Mod(string module, Layer layer, params string[] references) =>
        new($"{module}.{layer}", module, layer, references, false);

    private static readonly ProjectNode Host = new("Freight.Api", ProjectModel.HostModule, Layer.Host,
        ["Shipments.Infrastructure", "Carriers.Infrastructure"], UsesAspNetCoreDirectly: true);

    /// <summary>A graph that follows every rule: two modules communicating through Contracts.</summary>
    private static List<ProjectNode> CompliantGraph() =>
    [
        Bb(Layer.Domain),
        Bb(Layer.Application, "BuildingBlocks.Domain"),
        Bb(Layer.Infrastructure, "BuildingBlocks.Application", "BuildingBlocks.Domain"),
        Bb(Layer.Contracts),
        Mod("Shipments", Layer.Domain, "BuildingBlocks.Domain"),
        Mod("Shipments", Layer.Application, "Shipments.Domain", "BuildingBlocks.Application", "Carriers.Contracts"),
        Mod("Shipments", Layer.Infrastructure, "Shipments.Application", "BuildingBlocks.Infrastructure"),
        Mod("Shipments", Layer.Contracts, "BuildingBlocks.Contracts"),
        Mod("Carriers", Layer.Domain, "BuildingBlocks.Domain"),
        Mod("Carriers", Layer.Application, "Carriers.Domain"),
        Mod("Carriers", Layer.Infrastructure, "Carriers.Application"),
        Mod("Carriers", Layer.Contracts, "BuildingBlocks.Contracts"),
        Host,
    ];

    private static List<ProjectNode> With(List<ProjectNode> graph, ProjectNode replacement) =>
        graph.Select(p => p.Name == replacement.Name ? replacement : p).ToList();

    private static List<ProjectNode> CompliantWith(ProjectNode replacement) => With(CompliantGraph(), replacement);

    [Fact]
    public void Compliant_graph_has_no_violations()
    {
        var graph = CompliantGraph();

        Assert.Empty(DependencyRules.ProjectsMustBeClassified(graph));
        Assert.Empty(DependencyRules.LayersMustOnlyReferenceAllowedLayers(graph));
        Assert.Empty(DependencyRules.CrossModuleReferencesMustTargetContracts(graph));
        Assert.Empty(DependencyRules.BuildingBlocksMustNotReferenceModules(graph));
        Assert.Empty(DependencyRules.NothingMayReferenceTheHost(graph));
        Assert.Empty(DependencyRules.InnerLayersMustNotDependOnAspNetCore(graph));
        Assert.Empty(DependencyRules.ProjectGraphMustBeAcyclic(graph));
        Assert.Empty(DependencyRules.ModuleGraphMustBeAcyclic(graph));
    }

    [Theory]
    [InlineData("Shipments.Application")]
    [InlineData("Shipments.Infrastructure")]
    [InlineData("Shipments.Contracts")]
    public void Domain_must_not_reference_other_layers(string target)
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Domain, "BuildingBlocks.Domain", target));

        Assert.Single(DependencyRules.LayersMustOnlyReferenceAllowedLayers(graph));
    }

    [Fact]
    public void Domain_must_not_reference_another_module()
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Domain, "Carriers.Domain"));

        Assert.Single(DependencyRules.CrossModuleReferencesMustTargetContracts(graph));
    }

    [Fact]
    public void Application_must_not_reference_infrastructure()
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Application, "Shipments.Domain", "BuildingBlocks.Infrastructure"));

        Assert.Single(DependencyRules.LayersMustOnlyReferenceAllowedLayers(graph));
    }

    [Fact]
    public void Application_must_not_reference_another_modules_infrastructure()
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Application, "Shipments.Domain", "Carriers.Infrastructure"));

        Assert.NotEmpty(DependencyRules.LayersMustOnlyReferenceAllowedLayers(graph));
        Assert.Single(DependencyRules.CrossModuleReferencesMustTargetContracts(graph));
    }

    [Fact]
    public void Application_must_not_reference_another_modules_application()
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Application, "Shipments.Domain", "Carriers.Application"));

        Assert.Empty(DependencyRules.LayersMustOnlyReferenceAllowedLayers(graph));
        Assert.Single(DependencyRules.CrossModuleReferencesMustTargetContracts(graph));
    }

    [Fact]
    public void Infrastructure_must_not_reference_another_modules_infrastructure()
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Infrastructure, "Shipments.Application", "Carriers.Infrastructure"));

        Assert.Single(DependencyRules.CrossModuleReferencesMustTargetContracts(graph));
    }

    [Theory]
    [InlineData("BuildingBlocks.Domain")]
    [InlineData("Shipments.Domain")]
    [InlineData("Shipments.Infrastructure")]
    public void Contracts_must_not_reference_domain_or_infrastructure(string target)
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Contracts, target));

        Assert.Single(DependencyRules.LayersMustOnlyReferenceAllowedLayers(graph));
    }

    [Fact]
    public void BuildingBlocks_must_not_reference_a_module()
    {
        var graph = CompliantWith(Bb(Layer.Application, "BuildingBlocks.Domain", "Shipments.Contracts"));

        Assert.Single(DependencyRules.BuildingBlocksMustNotReferenceModules(graph));
    }

    [Fact]
    public void Nothing_may_reference_the_host()
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Infrastructure, "Shipments.Application", "Freight.Api"));

        Assert.Single(DependencyRules.NothingMayReferenceTheHost(graph));
    }

    [Fact]
    public void Inner_layers_must_not_use_AspNetCore_directly()
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Application, ["Shipments.Domain"]) with { UsesAspNetCoreDirectly = true });

        Assert.Single(DependencyRules.InnerLayersMustNotDependOnAspNetCore(graph));
    }

    [Fact]
    public void Inner_layers_must_not_use_AspNetCore_transitively()
    {
        var graph = CompliantWith(Bb(Layer.Domain) with { UsesAspNetCoreDirectly = true });

        var violations = DependencyRules.InnerLayersMustNotDependOnAspNetCore(graph);

        Assert.Contains(violations, v => v.StartsWith("Shipments.Application", StringComparison.Ordinal) && v.Contains("via BuildingBlocks.Domain", StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_may_use_AspNetCore()
    {
        var graph = CompliantWith(Mod("Shipments", Layer.Infrastructure, ["Shipments.Application"]) with { UsesAspNetCoreDirectly = true });

        Assert.Empty(DependencyRules.InnerLayersMustNotDependOnAspNetCore(graph));
    }

    [Fact]
    public void Project_cycles_are_detected()
    {
        var graph = CompliantWith(Bb(Layer.Domain, "BuildingBlocks.Application"));

        Assert.NotEmpty(DependencyRules.ProjectGraphMustBeAcyclic(graph));
    }

    [Fact]
    public void Module_cycles_are_detected_even_through_contracts()
    {
        var graph = With(
            CompliantWith(Mod("Shipments", Layer.Contracts, "Carriers.Contracts")),
            Mod("Carriers", Layer.Contracts, "Shipments.Contracts"));

        Assert.Empty(DependencyRules.CrossModuleReferencesMustTargetContracts(graph));
        Assert.NotEmpty(DependencyRules.ModuleGraphMustBeAcyclic(graph));
    }

    [Fact]
    public void Unclassified_projects_are_reported()
    {
        var graph = CompliantGraph();
        graph.Add(new ProjectNode("Shipments.Helpers", "Shipments", Layer.Unknown, [], false));

        Assert.Single(DependencyRules.ProjectsMustBeClassified(graph));
    }

    [Theory]
    [InlineData("Shipments.Domain", Layer.Domain)]
    [InlineData("BuildingBlocks.Application", Layer.Application)]
    [InlineData("Shipments.Infrastructure", Layer.Infrastructure)]
    [InlineData("Carriers.Contracts", Layer.Contracts)]
    [InlineData("Shipments.DomainHelpers", Layer.Unknown)]
    public void Layer_is_derived_from_the_name_suffix(string name, Layer expected)
    {
        Assert.Equal(expected, ProjectModel.LayerFromName(name));
    }

    [Fact]
    public void Controller_rule_detects_forbidden_dependencies()
    {
        var violations = ControllerRules.ControllersMustNotDependOn(
            [typeof(CompliantController), typeof(ViolatingController), typeof(ViolatingThroughGenericController)],
            type => type == typeof(FakeInfrastructureService));

        Assert.Equal(2, violations.Count);
        Assert.Contains(violations, v => v.Contains(nameof(ViolatingController) + " ", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains(nameof(ViolatingThroughGenericController), StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_types_are_identified_by_assembly_name()
    {
        Assert.True(ControllerRules.IsInfrastructureType(typeof(BuildingBlocks.Infrastructure.DependencyInjection)));
        Assert.False(ControllerRules.IsInfrastructureType(typeof(BuildingBlocks.Application.Results.Result)));
    }

    public sealed class FakeInfrastructureService;

    public interface IFakeAbstraction;

    public sealed class CompliantController(IFakeAbstraction abstraction) : ControllerBase
    {
        public IFakeAbstraction Abstraction { get; } = abstraction;
    }

    public sealed class ViolatingController(FakeInfrastructureService service) : ControllerBase
    {
        public FakeInfrastructureService Service { get; } = service;
    }

    public sealed class ViolatingThroughGenericController : ControllerBase
    {
        public IActionResult Get([FromServices] IEnumerable<FakeInfrastructureService> services) => Ok(services.Count());
    }
}
