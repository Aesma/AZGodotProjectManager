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
            AZGodotBuildTool generate [--target game|editor] [--ide format] [--platform {platforms}] [--arch {architectures}] [--config debug|release]
            AZGodotBuildTool build|clean|rebuild [--target game|editor] [--platform {platforms}] [--arch {architectures}] [--config debug|release]
            AZGodotBuildTool export --preset <name> [--config debug|release] [--platform {platforms}] [--arch {architectures}]
            export builds Game only. Set GODOT to the editor executable or put godot on PATH.
            All commands accept -Platform=..., -Arch=..., -Target=Game|Editor and -Config=Debug|Release.
            generate accepts -ProjectFileFormat={formats} and the following switches: {flags}.
            Repeat or mix options to request several formats. The local default is {BuildHostPlatform.Current.DefaultProjectFileFormat}.
            Optional: --compiler name-or-path, --generator name, --toolset name, --toolchain-file path.
            Equivalent: -Compiler=..., -Generator=..., -Toolset=..., -ToolchainFile=....
            Run from a Godot project or any of its subdirectories. Builds default to this OS, Game and Debug.
            CMake chooses the compiler, generator and target architecture unless specified. Tool paths are project-relative.
            For cross builds select a compatible toolchain. Use generate --ide {toolChain.BackendName.ToLowerInvariant()} to export a foreign target.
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
            string? command = args is ["build" or "clean" or "rebuild" or "generate" or "export", ..] ? args[0] : null;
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
            var project = ProjectDiscovery.Find(Environment.CurrentDirectory);
            Directory.CreateDirectory(project.BuildDirectory);
            using var buildLock = new FileStream(Path.Combine(project.BuildDirectory, "build.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var request = target.Request.ResolvePaths(project);
            if (command != "clean" && request.ToolchainFile != null && !File.Exists(request.ToolchainFile))
            {
                throw new InvalidOperationException($"Toolchain file not found: {request.ToolchainFile}");
            }
            var platform = BuildPlatform.Get(target.Platform);
            if (target.Request != request)
            {
                target = target with { Request = request };
                chain = platform.CreateToolChain(target);
            }
            var libraries = command == "clean" ? [] : ProjectDiscovery.DiscoverLibraries(project);
            var rules = new ModuleRulesLoader(project, libraries);
            bool backendOnly = formats.SetEquals([new ProjectFileFormat(chain.BackendName)]);
            target = command == "clean" ? chain.ResolveCleanTarget(project)
                : chain.ResolveTarget(project, backendOnly, rules.HasActiveModules(target.Type));
            if (chain.Target != target)
            {
                chain = platform.CreateToolChain(target);
            }
            var builder = new NativeBuilder(chain, formats, libraries, rules);
            Console.WriteLine($"Project: {project.Root} ({target.Type} {target.Configuration}, {target.Key}, Godot API {project.ApiVersion})");
            switch (command)
            {
                case "export": GameExporter.Export(project, builder, target, options.Preset!); break;
                case "generate": builder.Generate(project); break;
                case "build": builder.Build(project); break;
                case "clean": builder.Clean(project); break;
                case "rebuild": builder.Rebuild(project); break;
                default: return 2;
            }
            return 0;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException
                                     or System.ComponentModel.Win32Exception or System.Text.Json.JsonException
                                     or MemberAccessException or System.Reflection.TargetInvocationException)
        {
            var error = e is System.Reflection.TargetInvocationException ? e.GetBaseException() : e;
            Console.Error.WriteLine($"AZGodotBuildTool: {error.Message}");
            return 1;
        }
    }
}
