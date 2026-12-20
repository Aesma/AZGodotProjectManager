using System.Globalization;

namespace AZGodotBuildTool;

internal class GodotPlatform
{
    public virtual string RuntimeDestination => "";
    public virtual bool LibraryExists(string path) => File.Exists(path);
    public virtual void AddFeatures(HashSet<string> features, BuildTarget target) { }

    public HashSet<string> GetFeatures(BuildTarget target)
    {
        string config = target.Configuration.ToLowerInvariant();
        var features = new HashSet<string>(StringComparer.Ordinal)
        {
            target.PlatformName, target.Architecture.Name, target.Architecture.Family,
            target.Architecture.Bits.ToString(CultureInfo.InvariantCulture),
            config, "pc", "single", "threads", "template", "template_" + config
        };
        AddFeatures(features, target);
        return features;
    }
}
