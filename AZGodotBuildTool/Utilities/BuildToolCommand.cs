namespace AZGodotBuildTool;

// Keep the executable and its prefix arguments separate until the IDE serializes a command.
internal sealed record BuildToolCommand(string Executable, IReadOnlyList<string> Arguments)
{
    public static BuildToolCommand Resolve(GodotProject project)
    {
        string path = project.BuildToolPath ?? Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot locate the AZGodotBuildTool executable.");
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"AZGodotBuildTool tool not found: {path}");
        }
        if (Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase))
        {
            return new("dotnet", [path]);
        }
        if (project.BuildToolPath is null && Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return new(path, [typeof(BuildToolCommand).Assembly.Location]);
        }
        return new(path, []);
    }
}
