namespace AZGodotBuildTool;

// Keep the executable and its prefix arguments separate until the IDE serializes a command.
internal sealed record BuildToolCommand(string Executable, IReadOnlyList<string> Prefix, BuildTarget Target)
{
    public IReadOnlyList<string> ArgumentsFor(string configuration, params string[] command)
    {
        var args = new List<string>(Prefix);
        args.AddRange(command);
        args.AddRange(["--target", Target.Type.ToString().ToLowerInvariant(),
            "--config", configuration.ToLowerInvariant(), "--platform", Target.PlatformName]);
        var request = Target.Request;
        // Replaying an inferred architecture as an explicit request could change the generator's flags.
        if (request.ExplicitArchitecture)
        {
            args.AddRange(["--arch", Target.Architecture.Name]);
        }
        Add("--compiler", request.Compiler);
        Add("--generator", request.Generator);
        Add("--toolset", request.Toolset);
        Add("--toolchain-file", request.ToolchainFile);
        return args.AsReadOnly();

        void Add(string option, string? value)
        {
            if (value != null)
            {
                args.AddRange([option, value]);
            }
        }
    }

    public static BuildToolCommand Resolve(GodotProject project, BuildTarget target)
    {
        string path = project.BuildToolPath ?? Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot locate the AZGodotBuildTool executable.");
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"AZGodotBuildTool tool not found: {path}");
        }
        if (Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase))
        {
            return new("dotnet", [path], target);
        }
        if (project.BuildToolPath is null && Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return new(path, [typeof(BuildToolCommand).Assembly.Location], target);
        }
        return new(path, [], target);
    }
}
