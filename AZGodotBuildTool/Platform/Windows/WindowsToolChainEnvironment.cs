using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace AZGodotBuildTool;

internal sealed record WindowsToolChainEnvironment(
    string CompilerId, string CompilerPath, string CompilerVersion, string Generator,
    string PlatformToolset, string SdkVersion, string LinkerPath,
    IReadOnlyDictionary<CppStandardVersion, string> Standards)
    : ToolChainEnvironment(CompilerId, CompilerPath, CompilerVersion, Generator)
{
    private sealed record Defaults(string[] Definitions, string Runtime, string? Standard, string Options);
    private readonly Dictionary<(string Project, string Configuration), Defaults> defaults = [];

    public override string StandardOption(CppStandardVersion standard) => Standards[standard];

    protected override CompileUnit CompleteCore(CompileUnit unit)
    {
        string project = Path.Combine(unit.BackendProjectDirectory, unit.BackendTarget + ".vcxproj");
        var key = (project, unit.Target.Configuration);
        if (!defaults.TryGetValue(key, out var settings))
        {
            settings = ReadDefaults(project, unit.Target.Configuration);
            defaults.Add(key, settings);
        }

        string expected = StandardOption(unit.CppStandard);
        var options = new List<string>();
        // File API fragments use native quoting, including paths and /D values with spaces.
        foreach (string fragment in unit.CommandFragments.Append(settings.Options))
        {
            foreach (Match token in Regex.Matches(fragment, """(?:[^\s"]+|"(?:\\.|[^"\\])*")+"""))
            {
                string value = token.Value.Trim('"');
                if (!value.StartsWith('/') && !value.StartsWith('-'))
                {
                    continue;
                }
                string flag = value[1..];
                if (flag.StartsWith("std:c++", StringComparison.Ordinal) && "/" + flag != expected)
                {
                    throw new InvalidOperationException($"Unexpected '/{flag}' for '{unit.SourceFile}', expected {expected}.");
                }
                if (flag is "utf-8" or "permissive-" || flag.StartsWith("Zc:", StringComparison.Ordinal) ||
                    flag.StartsWith("EH", StringComparison.Ordinal) || flag.StartsWith("arch:", StringComparison.Ordinal))
                {
                    options.Add("/" + flag);
                }
            }
        }
        if (settings.Standard != null && settings.Standard != expected)
        {
            throw new InvalidOperationException($"CMake and MSBuild disagree on the C++ mode for '{unit.SourceFile}'.");
        }
        options.Add(settings.Runtime);
        options.Add(expected);
        return unit with
        {
            Definitions = settings.Definitions.Concat(unit.Definitions).Distinct(StringComparer.Ordinal).ToArray(),
            CompileOptions = options.Distinct(StringComparer.Ordinal).ToArray()
        };
    }

    protected override IReadOnlyList<string> CreateArguments(CompileUnit unit)
    {
        var args = new List<string> { CompilerPath };
        args.AddRange(unit.CompileOptions);
        args.AddRange(unit.Definitions.Select(definition => "/D" + definition));
        args.AddRange(unit.IncludeDirectories.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => "/I" + path));
        args.AddRange(unit.SystemIncludeDirectories.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => "/external:I" + path));
        args.Add("/c");
        args.Add(unit.SourceFile);
        return args.AsReadOnly();
    }

    // MSBuild injects flags not present in File API defines. Read only the configured
    // native target, never ResourceCompile or the developer's NMake project.
    private static Defaults ReadDefaults(string path, string configuration)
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
        string condition = $"'$(Configuration)|$(Platform)'=='{configuration}|x64'";
        XElement Group(string kind, string? label = null) => project.Elements(ns + kind)
            .FirstOrDefault(group => (string?)group.Attribute("Condition") == condition &&
                (label == null || (string?)group.Attribute("Label") == label))
            ?? throw new InvalidOperationException($"Missing {kind} in '{path}' for {configuration}.");
        var config = Group("PropertyGroup", "Configuration");
        var compile = Group("ItemDefinitionGroup").Element(ns + "ClCompile")
            ?? throw new InvalidOperationException($"Missing ClCompile in '{path}' for {configuration}.");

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
        string runtime = (string?)compile.Element(ns + "RuntimeLibrary") switch
        {
            "MultiThreaded" => "/MT",
            "MultiThreadedDebug" => "/MTd",
            "MultiThreadedDLL" => "/MD",
            "MultiThreadedDebugDLL" => "/MDd",
            _ => throw new InvalidOperationException($"Missing or invalid RuntimeLibrary in '{path}' for {configuration}.")
        };
        string? mode = (string?)compile.Element(ns + "LanguageStandard");
        return new Defaults([.. defines], runtime, mode?.Replace("stdcpp", "/std:c++", StringComparison.Ordinal),
            (string?)compile.Element(ns + "AdditionalOptions") ?? "");
    }
}
