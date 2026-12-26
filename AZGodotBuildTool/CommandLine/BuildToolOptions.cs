namespace AZGodotBuildTool;

internal sealed class BuildToolOptions(string? command)
{
    public string? Command { get; } = command;
    public bool Help { get; private set; }
    public DesktopPlatform? Platform { get; private set; }
    public Architecture? Architecture { get; private set; }
    public TargetType TargetType { get; private set; } = TargetType.Game;
    public string? Preset { get; private set; }
    public string Configuration { get; private set; } = BuildTarget.Configurations[0];
    private ToolChainRequest Request { get; set; } = new();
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

    [CommandLine("--target")]
    [CommandLine("-Target=")]
    private bool SetTarget(string value)
    {
        if (value.Equals("game", StringComparison.OrdinalIgnoreCase))
        {
            TargetType = TargetType.Game;
        }
        else if (value.Equals("editor", StringComparison.OrdinalIgnoreCase))
        {
            TargetType = TargetType.Editor;
        }
        else
        {
            return false;
        }
        return true;
    }

    [CommandLine("--preset")]
    private bool SetPreset(string value)
    {
        if (Command != "export")
        {
            return false;
        }
        Preset = value;
        return true;
    }

    [CommandLine("--config")]
    [CommandLine("-Config=")]
    private bool SetConfiguration(string value)
    {
        var configuration = BuildTarget.Configurations.FirstOrDefault(name => name.Equals(value, StringComparison.OrdinalIgnoreCase));
        if (configuration is null)
        {
            return false;
        }
        Configuration = configuration;
        return true;
    }

    [CommandLine("--compiler")]
    [CommandLine("-Compiler=")]
    private bool SetCompiler(string value)
    {
        Request = Request with { Compiler = value };
        return true;
    }

    [CommandLine("--generator")]
    [CommandLine("-Generator=")]
    private bool SetGenerator(string value)
    {
        Request = Request with { Generator = value };
        return true;
    }

    [CommandLine("--toolset")]
    [CommandLine("-Toolset=")]
    private bool SetToolset(string value)
    {
        Request = Request with { Toolset = value };
        return true;
    }

    [CommandLine("--toolchain-file")]
    [CommandLine("-ToolchainFile=")]
    private bool SetToolchainFile(string value)
    {
        Request = Request with { ToolchainFile = value };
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
        if (Command == "export" && (TargetType != TargetType.Game || Preset == null))
        {
            throw new InvalidOperationException("export requires --preset <name> and only supports --target game.");
        }
        var platform = Platform ?? BuildHostPlatform.Current.Platform;
        var policy = BuildPlatform.Get(platform);
        var target = new BuildTarget(platform, Architecture ?? policy.DefaultArchitecture, Configuration)
        {
            Type = TargetType,
            Request = Request with { ExplicitArchitecture = Architecture.HasValue }
        };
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
        return formats;
    }
}
