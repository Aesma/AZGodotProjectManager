namespace AZGodotBuildTool;

// Created alongside add_library. Keep source ownership even when the same path
// is compiled by several SHARED targets or a per-product OBJECT target.
internal sealed class CMakeTargetMap
{
    internal sealed record Target(NativeProduct Product, string Kind)
    {
        public Dictionary<string, NativeModule?> Sources { get; } = new(BuildHostPlatform.Current.PathComparer);
    }

    private readonly Dictionary<string, Target> targets = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, Target> Targets => targets;

    public Target Add(string name, NativeProduct product, string kind)
    {
        var target = new Target(product, kind);
        if (!targets.TryAdd(name, target))
        {
            throw new InvalidOperationException($"Duplicate CMake target '{name}'.");
        }
        return target;
    }
}
