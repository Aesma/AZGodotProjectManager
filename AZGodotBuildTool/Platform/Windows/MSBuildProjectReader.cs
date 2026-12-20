using System.Xml;
using System.Xml.Linq;

namespace AZGodotBuildTool;

// Only CMake's backend projects describe MSBuild's implicit ClCompile settings.
// Never read the developer's NMake project or the ResourceCompile settings.
internal sealed class MSBuildProjectReader
{
    internal sealed record Settings(string[] Definitions, string? Runtime, string? Standard, string Options);
    private readonly Dictionary<(string Project, string Configuration, string Platform), Settings> cache = [];

    public Settings Read(CompileUnit unit, string platform)
    {
        string path = Path.Combine(unit.BackendProjectDirectory, unit.BackendTarget + ".vcxproj");
        var key = (path, unit.Target.Configuration, platform);
        if (!cache.TryGetValue(key, out var settings))
        {
            settings = ReadProject(path, unit.Target.Configuration, platform);
            cache.Add(key, settings);
        }
        return settings;
    }

    private static Settings ReadProject(string path, string configuration, string platform)
    {
        XElement project;
        try
        {
            project = XElement.Load(path);
        }
        catch (XmlException e)
        {
            throw new InvalidOperationException($"Invalid CMake target project '{path}': {e.Message}", e);
        }

        XNamespace ns = project.Name.Namespace;
        string condition = $"'$(Configuration)|$(Platform)'=='{configuration}|{platform}'";
        XElement Group(string kind, string? label = null) => project.Elements(ns + kind)
            .FirstOrDefault(group => string.Equals((string?)group.Attribute("Condition"), condition, StringComparison.OrdinalIgnoreCase) &&
                (label == null || (string?)group.Attribute("Label") == label))
            ?? throw new InvalidOperationException($"Missing {kind} in '{path}' for {configuration}|{platform}.");
        var config = Group("PropertyGroup", "Configuration");
        var compile = Group("ItemDefinitionGroup").Element(ns + "ClCompile")
            ?? throw new InvalidOperationException($"Missing ClCompile in '{path}' for {configuration}|{platform}.");

        var defines = new List<string>();
        if ((string?)config.Element(ns + "ConfigurationType") == "DynamicLibrary")
        {
            defines.Add("_WINDLL");
        }
        switch ((string?)config.Element(ns + "CharacterSet"))
        {
            case "MultiByte": defines.Add("_MBCS"); break;
            case "Unicode": defines.AddRange(["UNICODE", "_UNICODE"]); break;
        }
        string definitions = (string?)compile.Element(ns + "PreprocessorDefinitions") ?? "";
        defines.AddRange(definitions.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Where(definition => definition != "%(PreprocessorDefinitions)").Select(Uri.UnescapeDataString));
        string? runtime = (string?)compile.Element(ns + "RuntimeLibrary");
        string? mode = (string?)compile.Element(ns + "LanguageStandard");
        string options = (string?)compile.Element(ns + "AdditionalOptions") ?? "";
        return new Settings([.. defines], runtime, mode?.Replace("stdcpp", "/std:c++", StringComparison.Ordinal),
            options.Replace("%(AdditionalOptions)", "", StringComparison.Ordinal));
    }
}
