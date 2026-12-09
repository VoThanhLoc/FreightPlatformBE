namespace FreightPlatform.ArchitectureTests;

/// <summary>
/// Pure rule functions over a project graph. Each returns human-readable violations; an empty list means compliant.
/// Keeping rules pure lets the tests prove each rule against deliberately broken graphs.
/// </summary>
public static class DependencyRules
{
    private static readonly Dictionary<Layer, Layer[]> AllowedTargetLayers = new()
    {
        [Layer.Domain] = [Layer.Domain],
        [Layer.Application] = [Layer.Domain, Layer.Application, Layer.Contracts],
        [Layer.Infrastructure] = [Layer.Domain, Layer.Application, Layer.Infrastructure, Layer.Contracts],
        [Layer.Contracts] = [Layer.Contracts],
    };

    /// <summary>Every project lives in a known location and has a recognized layer suffix, so no project escapes the rules.</summary>
    public static IReadOnlyList<string> ProjectsMustBeClassified(IReadOnlyCollection<ProjectNode> projects) =>
        projects
            .Where(p => p.Layer == Layer.Unknown || p.Module.StartsWith("Unknown:", StringComparison.Ordinal))
            .Select(p => $"{p.Name}: must live under src/Host, src/BuildingBlocks or src/Modules/<Module> and end with .Domain, .Application, .Infrastructure or .Contracts.")
            .ToList();

    /// <summary>Clean Architecture direction: which layers each layer may reference. The Host may reference any layer.</summary>
    public static IReadOnlyList<string> LayersMustOnlyReferenceAllowedLayers(IReadOnlyCollection<ProjectNode> projects) =>
        Edges(projects)
            .Where(e => AllowedTargetLayers.TryGetValue(e.Source.Layer, out var allowed) && !allowed.Contains(e.Target.Layer))
            .Select(e => $"{e.Source.Name} ({e.Source.Layer}) must not reference {e.Target.Name} ({e.Target.Layer}).")
            .ToList();

    /// <summary>Modules communicate only through Contracts. The Host is exempt because it is the composition root.</summary>
    public static IReadOnlyList<string> CrossModuleReferencesMustTargetContracts(IReadOnlyCollection<ProjectNode> projects) =>
        Edges(projects)
            .Where(e => e.Source.Layer != Layer.Host
                && e.Source.Module != e.Target.Module
                && e.Target.Module != ProjectModel.BuildingBlocksModule
                && e.Target.Layer != Layer.Contracts)
            .Select(e => $"{e.Source.Name} (module {e.Source.Module}) must not reference {e.Target.Name} of module {e.Target.Module}; reference its Contracts instead.")
            .ToList();

    /// <summary>BuildingBlocks are business-agnostic and must not depend on any business module.</summary>
    public static IReadOnlyList<string> BuildingBlocksMustNotReferenceModules(IReadOnlyCollection<ProjectNode> projects) =>
        Edges(projects)
            .Where(e => e.Source.Module == ProjectModel.BuildingBlocksModule
                && e.Target.Module != ProjectModel.BuildingBlocksModule)
            .Select(e => $"{e.Source.Name} must not reference {e.Target.Name}; BuildingBlocks may only reference BuildingBlocks.")
            .ToList();

    /// <summary>The Host is the composition root; nothing may depend on it.</summary>
    public static IReadOnlyList<string> NothingMayReferenceTheHost(IReadOnlyCollection<ProjectNode> projects) =>
        Edges(projects)
            .Where(e => e.Target.Layer == Layer.Host && e.Source.Layer != Layer.Host)
            .Select(e => $"{e.Source.Name} must not reference the host project {e.Target.Name}.")
            .ToList();

    /// <summary>Domain, Application and Contracts must not depend on ASP.NET Core, directly or through referenced projects.</summary>
    public static IReadOnlyList<string> InnerLayersMustNotDependOnAspNetCore(IReadOnlyCollection<ProjectNode> projects)
    {
        var byName = projects.ToDictionary(p => p.Name);

        return projects
            .Where(p => p.Layer is Layer.Domain or Layer.Application or Layer.Contracts)
            .SelectMany(p => TransitiveClosure(p, byName)
                .Prepend(p)
                .Distinct()
                .Where(dependency => dependency.UsesAspNetCoreDirectly)
                .Select(dependency => dependency == p
                    ? $"{p.Name} ({p.Layer}) must not depend on ASP.NET Core."
                    : $"{p.Name} ({p.Layer}) must not depend on ASP.NET Core (via {dependency.Name})."))
            .ToList();
    }

    /// <summary>Package id prefixes of persistence technology that only Infrastructure (and the Host) may use.</summary>
    public static readonly string[] PersistencePackagePrefixes = ["Microsoft.EntityFrameworkCore", "Microsoft.Data.SqlClient"];

    /// <summary>
    /// Domain, Application and Contracts must not depend on EF Core or SQL Server client packages, directly or through
    /// referenced projects. Persistence belongs to each module's Infrastructure.
    /// </summary>
    public static IReadOnlyList<string> InnerLayersMustNotDependOnPersistence(IReadOnlyCollection<ProjectNode> projects)
    {
        var byName = projects.ToDictionary(p => p.Name);

        return projects
            .Where(p => p.Layer is Layer.Domain or Layer.Application or Layer.Contracts)
            .SelectMany(p => TransitiveClosure(p, byName)
                .Prepend(p)
                .Distinct()
                .SelectMany(dependency => dependency.Packages
                    .Where(package => PersistencePackagePrefixes.Any(prefix => package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                    .Select(package => dependency == p
                        ? $"{p.Name} ({p.Layer}) must not reference persistence package {package}."
                        : $"{p.Name} ({p.Layer}) must not depend on persistence package {package} (via {dependency.Name}).")))
            .ToList();
    }

    /// <summary>No cycles between projects.</summary>
    public static IReadOnlyList<string> ProjectGraphMustBeAcyclic(IReadOnlyCollection<ProjectNode> projects) =>
        FindCycles(projects.ToDictionary(p => p.Name, p => (IEnumerable<string>)p.References))
            .Select(cycle => "Project cycle: " + string.Join(" -> ", cycle))
            .ToList();

    /// <summary>No cycles between modules (the Host is excluded; it references modules by design).</summary>
    public static IReadOnlyList<string> ModuleGraphMustBeAcyclic(IReadOnlyCollection<ProjectNode> projects)
    {
        var moduleGraph = Edges(projects)
            .Where(e => e.Source.Layer != Layer.Host && e.Source.Module != e.Target.Module)
            .GroupBy(e => e.Source.Module)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Target.Module).Distinct());

        return FindCycles(moduleGraph)
            .Select(cycle => "Module cycle: " + string.Join(" -> ", cycle))
            .ToList();
    }

    private static IEnumerable<(ProjectNode Source, ProjectNode Target)> Edges(IReadOnlyCollection<ProjectNode> projects)
    {
        var byName = projects.ToDictionary(p => p.Name);
        foreach (var source in projects)
        {
            foreach (var reference in source.References)
            {
                if (byName.TryGetValue(reference, out var target))
                {
                    yield return (source, target);
                }
            }
        }
    }

    private static IEnumerable<ProjectNode> TransitiveClosure(ProjectNode start, Dictionary<string, ProjectNode> byName)
    {
        var visited = new HashSet<string>();
        var stack = new Stack<string>(start.References);
        while (stack.Count > 0)
        {
            var name = stack.Pop();
            if (!visited.Add(name) || !byName.TryGetValue(name, out var node))
            {
                continue;
            }

            yield return node;
            foreach (var reference in node.References)
            {
                stack.Push(reference);
            }
        }
    }

    private static List<IReadOnlyList<string>> FindCycles(Dictionary<string, IEnumerable<string>> graph)
    {
        var cycles = new List<IReadOnlyList<string>>();
        var state = new Dictionary<string, bool>(); // false = on current path, true = finished
        var path = new List<string>();

        void Visit(string node)
        {
            if (state.TryGetValue(node, out var finished))
            {
                if (!finished)
                {
                    cycles.Add([.. path.Skip(path.IndexOf(node)), node]);
                }

                return;
            }

            state[node] = false;
            path.Add(node);
            foreach (var next in graph.GetValueOrDefault(node, []))
            {
                Visit(next);
            }

            path.RemoveAt(path.Count - 1);
            state[node] = true;
        }

        foreach (var node in graph.Keys)
        {
            Visit(node);
        }

        return cycles;
    }
}
