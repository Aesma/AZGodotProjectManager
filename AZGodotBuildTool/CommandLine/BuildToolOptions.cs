namespace AZGodotBuildTool;

internal sealed class BuildToolOptions(string? command)
{
    public string? Command { get; } = command;
    public bool Help { get; private set; }
    public DesktopPlatform? Platform { get; private set; }
    public string? Architecture { get; private set; }
    public string Configuration { get; private set; } = "Debug";
    public HashSet<ProjectFileFormat> Formats { get; } = [];

    [CommandLine("--help", "help")]
    [CommandLine("-h", "help", GlobalOnly = true)]
    private bool ShowHelp(string value)
    {
        Help = true;
        return true;
    }

    [CommandLine("--platform")]
    [CommandLine("-Platform=")]
    private bool SetPlatform(string value)
    {
        Platform = value switch
        {
            "windows" => DesktopPlatform.Windows,
            "linux" => DesktopPlatform.Linux,
            "macos" => DesktopPlatform.MacOS,
            _ => null
        };
        return Platform.HasValue;
    }

    [CommandLine("--arch")]
    [CommandLine("-Arch=")]
    private bool SetArchitecture(string value)
    {
        Architecture = value switch
        {
            "x64" or "x86_64" => "x86_64",
            "arm64" => "arm64",
            _ => null
        };
        return Architecture is not null;
    }

    [CommandLine("--config")]
    [CommandLine("-Config=")]
    private bool SetConfiguration(string value)
    {
        if (value is not ("debug" or "release"))
        {
            return false;
        }
        Configuration = value == "debug" ? "Debug" : "Release";
        return true;
    }

    [CommandLine("--ide")]
    private bool AddIde(string value) => value is "vs" or "cmake" &&
        AddFormat(value == "vs" ? "visualstudio" : value);

    [CommandLine("-VisualStudio", nameof(ProjectFileFormat.VisualStudio))]
    [CommandLine("-CMakefile", nameof(ProjectFileFormat.CMake))]
    [CommandLine("-ProjectFileFormat=")]
    private bool AddFormat(string value)
    {
        if (Command != "generate")
        {
            return false;
        }
        switch (value)
        {
            case "visualstudio":
                Formats.Add(ProjectFileFormat.VisualStudio);
                break;
            case "cmake":
                Formats.Add(ProjectFileFormat.CMake);
                break;
            case "visualstudiocode" or "xcode" or "rider":
                throw new InvalidOperationException($"Project format '{value}' is not implemented.");
            default:
                return false;
        }
        return true;
    }
}
