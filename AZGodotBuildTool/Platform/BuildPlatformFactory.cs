namespace AZGodotBuildTool;

internal abstract class BuildPlatformFactory
{
    protected abstract BuildPlatform CreatePlatform();
    protected abstract BuildHostPlatform CreateHost();

    private static readonly Lazy<Registry> Registered = new(Discover);
    public static void Initialize() => _ = Registered.Value;
    public static IEnumerable<string> PlatformNames => Platforms.Keys.Order(StringComparer.Ordinal).Select(name => name.ToLowerInvariant());
    internal static IReadOnlyDictionary<string, BuildPlatform> Platforms => Registered.Value.Platforms;
    internal static IReadOnlyDictionary<string, Architecture> Architectures => Registered.Value.Architectures;
    internal static BuildHostPlatform Host => Registered.Value.Host;

    private sealed record Registry(
        IReadOnlyDictionary<string, BuildPlatform> Platforms,
        IReadOnlyDictionary<string, Architecture> Architectures,
        BuildHostPlatform Host);

    private static Registry Discover()
    {
        var platforms = new Dictionary<string, BuildPlatform>(StringComparer.OrdinalIgnoreCase);
        var architectures = new Dictionary<string, Architecture>(StringComparer.OrdinalIgnoreCase);
        BuildHostPlatform? current = null;
        var factoryType = typeof(BuildPlatformFactory);
        foreach (var type in factoryType.Assembly.GetTypes()
                     .Where(type => !type.IsAbstract && type.IsSubclassOf(factoryType))
                     .OrderBy(type => type.FullName, StringComparer.Ordinal))
        {
            var factory = (BuildPlatformFactory)Activator.CreateInstance(type)!;
            var platform = factory.CreatePlatform();
            var host = factory.CreateHost();
            var name = platform.Platform.Name;
            if (string.IsNullOrWhiteSpace(name) || host.Platform != platform.Platform || !platforms.TryAdd(name, platform))
            {
                throw new InvalidOperationException($"Invalid or duplicate platform '{name}' from {type.Name}.");
            }
            foreach (var architecture in platform.Architectures)
            {
                foreach (string alias in architecture.Aliases)
                {
                    if (!architectures.TryAdd(alias, architecture) && architectures[alias] != architecture)
                    {
                        throw new InvalidOperationException($"Ambiguous architecture alias '{alias}' for {name}.");
                    }
                }
            }
            if (host.IsCurrent)
            {
                if (current is not null)
                {
                    throw new InvalidOperationException($"Conflicting hosts '{current.Platform}' and '{name}'.");
                }
                current = host;
            }
        }

        return new Registry(platforms.AsReadOnly(), architectures.AsReadOnly(),
            current ?? throw new InvalidOperationException("No registered platform supports this host."));
    }
}
