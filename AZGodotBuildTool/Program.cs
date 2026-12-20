namespace AZGodotBuildTool;

internal static class Program
{
    private static string Usage(BuildToolChain toolChain)
    {
        string platforms = string.Join('|', BuildPlatformFactory.PlatformNames);
        string architectures = string.Join('|', Architecture.Names);
        string formats = string.Join('|', ProjectGeneratorFactory.FormatNames);
        string flags = string.Join(", ", ProjectGeneratorFactory.FormatNames.Concat(ProjectGeneratorFactory.Aliases)
            .Select(name => "-" + name));
        return $"""
            AZGodotBuildTool generate [--ide format] [--platform {platforms}] [--arch {architectures}] [--config debug|release]
            AZGodotBuildTool build|clean|rebuild [--platform {platforms}] [--arch {architectures}] [--config debug|release]
            All commands accept -Platform=..., -Arch=... and -Config=Debug|Release.
            generate accepts -ProjectFileFormat={formats} and the following switches: {flags}.
            Repeat or mix options to request several formats. The local default is {BuildHostPlatform.Current.DefaultProjectFileFormat}.
            Foreign targets support only generate --ide {toolChain.BackendName.ToLowerInvariant()}.
            Run from a Godot project or any of its subdirectories. Builds default to this OS, process architecture and Debug.
            Godot {GodotApiRange.Supported}. The API follows [application] config/features in project.godot.
            [AZGodotBuildTool] tool_path and godot_cpp_path can be absolute or relative to the project root.
            Defaults: the current tool and <project>/.build/godot-cpp.
            Declare GDCLASS types under Source/<module> or addons/<addon>/Source/<module>.
            """;
    }

    private static int Main(string[] args)
    {
        try
        {
            BuildPlatformFactory.Initialize();
            string? command = args is ["build" or "clean" or "rebuild" or "generate", ..] ? args[0] : null;
            var options = new BuildToolOptions(command);
            bool valid = CommandLineArguments.ApplyTo(args.AsSpan(command is null ? 0 : 1), options);
            var target = valid && !options.Help ? options.GetTarget() :
                new BuildTarget(BuildHostPlatform.Current.Platform, BuildHostPlatform.Current.Architecture, options.Configuration);
            var chain = BuildPlatform.Get(target.Platform).CreateToolChain(target);
            ProjectGeneratorFactory.Initialize(chain.BackendName, chain.BackendAliases);
            if (!valid || options.Help)
            {
                (valid ? Console.Out : Console.Error).WriteLine(Usage(chain));
                return valid ? 0 : 2;
            }

            var formats = options.ResolveFormats(chain);
            var builder = new NativeBuilder(chain, formats);
            var project = ProjectDiscovery.Find(Environment.CurrentDirectory);
            Directory.CreateDirectory(project.BuildDirectory);
            using var buildLock = new FileStream(Path.Combine(project.BuildDirectory, "build.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            Console.WriteLine($"Project: {project.Root} ({target.Configuration}, {target.Key}, Godot API {project.ApiVersion})");
            switch (command)
            {
                case "generate": builder.Generate(project); break;
                case "build": builder.Build(project); break;
                case "clean": builder.Clean(project); break;
                case "rebuild": builder.Rebuild(project); break;
                default: return 2;
            }
            return 0;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException
                                     or System.ComponentModel.Win32Exception or System.Text.Json.JsonException
                                     or MemberAccessException or System.Reflection.TargetInvocationException)
        {
            var error = e is System.Reflection.TargetInvocationException ? e.GetBaseException() : e;
            Console.Error.WriteLine($"AZGodotBuildTool: {error.Message}");
            return 1;
        }
    }
}
