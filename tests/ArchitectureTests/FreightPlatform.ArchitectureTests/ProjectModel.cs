namespace FreightPlatform.ArchitectureTests;

public enum Layer
{
    Domain,
    Application,
    Infrastructure,
    Contracts,
    Host,
    Unknown,
}

/// <summary>A production project as seen by the architecture rules.</summary>
/// <param name="Name">Project name, for example <c>BuildingBlocks.Domain</c>.</param>
/// <param name="Module"><see cref="ProjectModel.BuildingBlocksModule"/>, <see cref="ProjectModel.HostModule"/> or a business module name (the folder under <c>src/Modules</c>).</param>
/// <param name="Layer">Derived from the project name suffix.</param>
/// <param name="References">Names of directly referenced projects.</param>
/// <param name="UsesAspNetCoreDirectly">Web SDK, <c>Microsoft.AspNetCore.App</c> framework reference or a <c>Microsoft.AspNetCore.*</c> package.</param>
/// <param name="Packages">Directly referenced NuGet package ids.</param>
public sealed record ProjectNode(string Name, string Module, Layer Layer, IReadOnlyList<string> References, bool UsesAspNetCoreDirectly, IReadOnlyList<string>? Packages = null)
{
    public IReadOnlyList<string> Packages { get; init; } = Packages ?? [];
}

public static class ProjectModel
{
    public const string BuildingBlocksModule = "BuildingBlocks";
    public const string HostModule = "Host";

    public static Layer LayerFromName(string projectName)
    {
        foreach (var layer in new[] { Layer.Domain, Layer.Application, Layer.Infrastructure, Layer.Contracts })
        {
            if (projectName.EndsWith("." + layer, StringComparison.Ordinal))
            {
                return layer;
            }
        }

        return Layer.Unknown;
    }
}
