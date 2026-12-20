namespace AZGodotBuildTool;

internal sealed class BuildToolOptions(string? command)
{
    public string? Command { get; } = command;
    public bool Help { get; private set; }
    public DesktopPlatform? Platform { get; private set; }
    public Architecture? Architecture { get; private set; }
    public string Configuration { get; private set; } = "Debug";
    public List<string> Formats { get; } = [];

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
        if (!DesktopPlatform.TryParse(value, out var platform))
        {
            return false;
        }
        Platform = platform;
        return true;
    }

    [CommandLine("--arch")]
    [CommandLine("-Arch=")]
    private bool SetArchitecture(string value)
    {
        if (!AZGodotBuildTool.Architecture.TryParse(value, out var architecture))
        {
            return false;
        }
        Architecture = architecture;
        return true;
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
    [CommandLine("-ProjectFileFormat=")]
    [CommandLine("-", CaptureName = true)]
    private bool AddFormat(string value)
    {
        if (Command != "generate" || string.IsNullOrWhiteSpace(value))
        {
            return false;
        }
        Formats.Add(value);
        return true;
    }

    public BuildTarget GetTarget()
    {
        var platform = Platform ?? BuildHostPlatform.Current.Platform;
        var policy = BuildPlatform.Get(platform);
        var target = new BuildTarget(platform, Architecture ?? policy.DefaultArchitecture, Configuration);
        policy.ValidateTarget(target);
        return target;
    }

    public IReadOnlySet<ProjectFileFormat> ResolveFormats(BuildToolChain toolChain)
    {
        var formats = new HashSet<ProjectFileFormat>();
        var target = toolChain.Target;
        var backend = new ProjectFileFormat(toolChain.BackendName);
        if (Command == "generate")
        {
            foreach (string name in Formats)
            {
                if (!ProjectGeneratorFactory.TryParse(name, out var format))
                {
                    throw new InvalidOperationException($"Unknown project format '{name}'.");
                }
                formats.Add(format);
            }
            if (formats.Count == 0)
            {
                formats.Add(target.IsNative ? BuildHostPlatform.Current.DefaultProjectFileFormat : backend);
            }
        }
        if (!target.IsNative && !formats.SetEquals([backend]))
        {
            throw new InvalidOperationException(
                $"Use generate --ide {backend.Name.ToLowerInvariant()} for {target.Key} on this host; build or clean on {target.Key}.");
        }
        return formats;
    }
}
