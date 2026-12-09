using System.Xml.Linq;

namespace FreightPlatform.ArchitectureTests;

/// <summary>
/// Builds the <see cref="ProjectNode"/> graph from every <c>.csproj</c> under <c>src</c>. New modules and projects
/// are picked up automatically; nothing here lists them by name.
/// </summary>
public static class SolutionScanner
{
    private static readonly Lazy<IReadOnlyList<ProjectNode>> Cached = new(Scan);

    public static IReadOnlyList<ProjectNode> Projects => Cached.Value;

    public static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "FreightPlatform.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate FreightPlatform.sln above " + AppContext.BaseDirectory);
    }

    private static IReadOnlyList<ProjectNode> Scan()
    {
        var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");
        var projectFiles = Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path))
            .ToList();

        return projectFiles.Select(path => Read(sourceRoot, path)).ToList();
    }

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj");

    private static ProjectNode Read(string sourceRoot, string projectPath)
    {
        var document = XDocument.Load(projectPath);
        var name = Path.GetFileNameWithoutExtension(projectPath);
        var directory = Path.GetDirectoryName(projectPath)!;

        var references = Items(document, "ProjectReference")
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', Path.DirectorySeparatorChar)))
            .ToList();

        var usesAspNetCore =
            string.Equals(document.Root?.Attribute("Sdk")?.Value, "Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase)
            || Items(document, "FrameworkReference").Any(include => include.Equals("Microsoft.AspNetCore.App", StringComparison.OrdinalIgnoreCase))
            || Items(document, "PackageReference").Any(include => include.StartsWith("Microsoft.AspNetCore.", StringComparison.OrdinalIgnoreCase));

        var module = ModuleOf(sourceRoot, directory);
        var layer = module == ProjectModel.HostModule ? Layer.Host : ProjectModel.LayerFromName(name);

        var packages = Items(document, "PackageReference").ToList();

        return new ProjectNode(name, module, layer, references, usesAspNetCore, packages);
    }

    private static IEnumerable<string> Items(XDocument document, string itemType) =>
        document.Descendants(itemType)
            .Select(element => element.Attribute("Include")?.Value)
            .OfType<string>();

    private static string ModuleOf(string sourceRoot, string projectDirectory)
    {
        var segments = Path.GetRelativePath(sourceRoot, projectDirectory)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return segments[0] switch
        {
            "Modules" when segments.Length > 1 => segments[1],
            "BuildingBlocks" => ProjectModel.BuildingBlocksModule,
            "Host" => ProjectModel.HostModule,
            var other => "Unknown:" + other,
        };
    }
}
