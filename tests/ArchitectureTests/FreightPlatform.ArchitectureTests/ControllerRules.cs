using System.Reflection;
using Microsoft.AspNetCore.Mvc;

namespace FreightPlatform.ArchitectureTests;

/// <summary>
/// Controllers depend on application abstractions only. Infrastructure implementations are wired in the composition root.
/// </summary>
public static class ControllerRules
{
    public static bool IsInfrastructureType(Type type) =>
        type.Assembly.GetName().Name?.EndsWith(".Infrastructure", StringComparison.Ordinal) == true;

    public static IReadOnlyList<string> ControllersMustNotDependOn(IEnumerable<Type> types, Func<Type, bool> isForbidden)
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        return types
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(controller =>
            {
                var used = controller.GetConstructors(members).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
                    .Concat(controller.GetFields(members).Select(f => f.FieldType))
                    .Concat(controller.GetProperties(members).Select(p => p.PropertyType))
                    .Concat(controller.GetMethods(members).SelectMany(m => m.GetParameters()).Select(p => p.ParameterType));

                return used.SelectMany(Expand).Where(isForbidden).Distinct()
                    .Select(forbidden => $"{controller.FullName} must not depend on {forbidden.FullName}.");
            })
            .ToList();
    }

    private static IEnumerable<Type> Expand(Type type)
    {
        if (type.HasElementType)
        {
            return Expand(type.GetElementType()!);
        }

        return type.IsGenericType
            ? type.GetGenericArguments().SelectMany(Expand).Prepend(type)
            : [type];
    }
}
