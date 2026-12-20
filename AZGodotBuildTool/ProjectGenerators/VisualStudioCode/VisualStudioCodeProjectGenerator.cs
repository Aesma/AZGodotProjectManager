namespace AZGodotBuildTool;

internal sealed class VisualStudioCodeProjectGenerator : ProjectGenerator
{
    public override ProjectFileFormat Format => new("VisualStudioCode");
    public override IReadOnlyList<string> Aliases => ["vscode"];
    public override IReadOnlyList<string> Configurations => BuildTarget.Configurations;
    public override bool SupportsTarget(BuildTarget target) => !target.ExportOnly;

    public override void Generate(GodotProject project, BuildTarget target,
        IReadOnlyList<NativeLibrary> libraries, IReadOnlyDictionary<string, IdeBuildSettings> settings)
    {
        var tool = BuildToolCommand.Resolve(project, target);
        var databases = new Dictionary<string, string>();
        string? activeDatabase = null;
        if (libraries.Count > 0)
        {
            string root = Path.Combine(BuildPaths.IdeDirectory(project), Format.Name, project.ApiVersion);
            foreach (var configuration in Configurations)
            {
                var variant = target with { Configuration = configuration };
                if (!settings.TryGetValue(configuration, out var model) || model.Target != variant)
                {
                    throw new InvalidOperationException($"Missing compilation data for {variant.Feature}.");
                }
                string path = Path.Combine(BuildPaths.ConfigPath(root, variant), "compile_commands.json");
                databases.Add(path, VisualStudioCodeCompilationDatabase.Serialize(libraries, model));
                if (variant == target)
                {
                    activeDatabase = path;
                }
            }
        }

        var tasks = VisualStudioCodeTasks.Create(tool, Configurations);
        string workspace = VisualStudioCodeWorkspace.Write(project, tasks, databases, activeDatabase);
        Console.WriteLine($"VS Code workspace: {workspace}");
    }
}
