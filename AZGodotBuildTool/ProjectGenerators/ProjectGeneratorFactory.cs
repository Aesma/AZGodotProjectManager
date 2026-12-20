namespace AZGodotBuildTool;

internal sealed class ProjectGeneratorFactory
{
    private readonly Dictionary<string, ProjectFileFormat> names = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ProjectFileFormat, Type> generators = [];
    private readonly HashSet<ProjectFileFormat> reserved = [];

    private static ProjectGeneratorFactory? registry;
    private static ProjectGeneratorFactory Current => registry
        ?? throw new InvalidOperationException("Project generators have not been registered.");

    public static IEnumerable<string> FormatNames => Current.names
        .Where(pair => pair.Key == pair.Value.Name && !Current.reserved.Contains(pair.Value)).Select(pair => pair.Key);

    public static IEnumerable<string> Aliases => Current.names
        .Where(pair => pair.Key != pair.Value.Name && !Current.reserved.Contains(pair.Value)).Select(pair => pair.Key);

    public static void Initialize(string backendName, IReadOnlyList<string> backendAliases) =>
        registry = new ProjectGeneratorFactory(backendName, backendAliases);

    private ProjectGeneratorFactory(string backendName, IReadOnlyList<string> backendAliases)
    {
        // A backend export shares the command-line namespace but doesn't need an IDE generator.
        Register(new ProjectFileFormat(backendName), backendAliases);
        foreach (var type in typeof(ProjectGenerator).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(ProjectGenerator)))
            .OrderBy(type => type.FullName, StringComparer.Ordinal))
        {
            var generator = (ProjectGenerator)Activator.CreateInstance(type)!;
            Register(generator.Format, generator.Aliases);
            if (generator.Configurations.Count == 0)
            {
                reserved.Add(generator.Format);
            }
            else
            {
                generators.Add(generator.Format, type);
            }
        }
    }

    private void Register(ProjectFileFormat format, IReadOnlyList<string> aliases)
    {
        foreach (var name in aliases.Prepend(format.Name))
        {
            if (string.IsNullOrWhiteSpace(name) || !names.TryAdd(name, format))
            {
                throw new InvalidOperationException($"Invalid or duplicate project format name or alias '{name}'.");
            }
        }
    }

    public static bool TryParse(string value, out ProjectFileFormat format)
    {
        if (!Current.names.TryGetValue(value, out format))
        {
            return false;
        }
        if (Current.reserved.Contains(format))
        {
            throw new InvalidOperationException($"Project format '{format}' is not implemented.");
        }
        return true;
    }

    public static ProjectGenerator Create(ProjectFileFormat format) =>
        Current.generators.TryGetValue(format, out var type)
            ? (ProjectGenerator)Activator.CreateInstance(type)!
            : throw new InvalidOperationException($"No project generator registered for '{format}'.");
}
