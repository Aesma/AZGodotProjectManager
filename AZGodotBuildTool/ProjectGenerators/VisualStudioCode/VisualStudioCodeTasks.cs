namespace AZGodotBuildTool;

internal static class VisualStudioCodeTasks
{
    public static object Create(BuildToolCommand tool, IReadOnlyList<string> configurations)
    {
        var tasks = new List<object>();
        foreach (var config in configurations)
        {
            foreach (var action in new[] { "Build", "Rebuild", "Clean", "IntelliSense" })
            {
                string[] command = action == "IntelliSense"
                    ? ["generate", "--ide", "vscode"]
                    : [action.ToLowerInvariant()];
                tasks.Add(new
                {
                    label = $"{action} {config}",
                    type = "process",
                    command = tool.Executable,
                    args = tool.ArgumentsFor(config, command),
                    options = new { cwd = "${workspaceFolder:Project}" },
                    group = action == "Build" ? new { kind = "build", isDefault = config == tool.Target.Configuration } : null,
                    problemMatcher = Array.Empty<string>()
                });
            }
        }
        return new { version = "2.0.0", tasks };
    }
}
