using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace FreightPlatform.ArchitectureTests;

/// <summary>
/// Each business module owns exactly one DbContext, in its own Infrastructure project. There is no central DbContext:
/// BuildingBlocks may only contain abstract persistence base types.
/// </summary>
public static class PersistenceRules
{
    /// <summary>Loads the compiled assemblies of the discovered projects that this test run can resolve.</summary>
    public static IReadOnlyList<Assembly> LoadProjectAssemblies(IEnumerable<ProjectNode> projects)
    {
        var assemblies = new List<Assembly>();
        foreach (var project in projects)
        {
            try
            {
                assemblies.Add(Assembly.Load(new AssemblyName(project.Name)));
            }
            catch (FileNotFoundException)
            {
                // Not referenced by the host (and therefore not deployed); project-level rules still cover it.
            }
        }

        return assemblies;
    }

    public static IReadOnlyList<string> DbContextsMustBeOwnedByModuleInfrastructure(IEnumerable<Type> types) =>
        ConcreteDbContexts(types)
            .Where(type => !IsModuleInfrastructureAssembly(type.Assembly))
            .Select(type => $"{type.FullName} ({type.Assembly.GetName().Name}): a concrete DbContext must live in a business module's .Infrastructure project, never in BuildingBlocks, Contracts or the host.")
            .ToList();

    public static IReadOnlyList<string> AtMostOneDbContextPerModule(IEnumerable<Type> types) =>
        ConcreteDbContexts(types)
            .GroupBy(type => type.Assembly)
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key.GetName().Name} defines {group.Count()} DbContexts ({string.Join(", ", group.Select(t => t.Name))}); a module owns exactly one.")
            .ToList();

    private static IEnumerable<Type> ConcreteDbContexts(IEnumerable<Type> types) =>
        types.Where(type => type is { IsClass: true, IsAbstract: false } && typeof(DbContext).IsAssignableFrom(type));

    private static bool IsModuleInfrastructureAssembly(Assembly assembly)
    {
        var name = assembly.GetName().Name ?? string.Empty;
        return name.EndsWith(".Infrastructure", StringComparison.Ordinal)
            && !name.StartsWith(ProjectModel.BuildingBlocksModule + ".", StringComparison.Ordinal);
    }
}
