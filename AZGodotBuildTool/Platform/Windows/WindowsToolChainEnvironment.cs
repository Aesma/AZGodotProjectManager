namespace AZGodotBuildTool;

internal sealed record WindowsToolChainEnvironment(
    ToolChainEnvironment.Settings Tools, string? VisualStudioVersion, string? PlatformToolset,
    string? ToolsetVersion, string? SdkVersion, string? RuntimeLibrary)
    : ToolChainEnvironment(Tools)
{
    private readonly MSBuildProjectReader projects = new();
    private bool UsesClSyntax => CompilerFrontend == "MSVC";

    public override string StandardOption(CppStandardVersion standard)
    {
        string option = base.StandardOption(standard);
        return UsesClSyntax && option.StartsWith("-std:", StringComparison.Ordinal) ? "/" + option[1..] : option;
    }

    public override CompileUnit CompleteArguments(CompileUnit unit, IReadOnlyList<string> arguments) =>
        UsesClSyntax ? ReadClOptions(unit, arguments, null, native: true) : PosixCompileOptions.CompleteArguments(unit, arguments);

    protected override CompileUnit CompleteCore(CompileUnit unit)
    {
        // Native quoting follows the host shell, even for a Windows cross target.
        var parse = BuildHostPlatform.Current.ParseArguments;
        var flags = unit.CommandFragments.SelectMany(parse).ToList();
        if (!UsesClSyntax)
        {
            return unit with { CompileOptions = flags.AsReadOnly() };
        }

        MSBuildProjectReader.Settings? settings = null;
        if (Generator.StartsWith("Visual Studio ", StringComparison.Ordinal))
        {
            settings = projects.Read(unit, GeneratorPlatform);
            foreach (string option in parse(settings.Options))
            {
                if (!flags.Contains(option, StringComparer.Ordinal))
                {
                    flags.Add(option);
                }
            }
        }
        return ReadClOptions(unit, flags, settings, native: false);
    }

    private CompileUnit ReadClOptions(CompileUnit unit, IReadOnlyList<string> input,
        MSBuildProjectReader.Settings? settings, bool native)
    {
        var arguments = new List<string>();
        var options = new List<string>();
        var definitions = new List<string>(settings?.Definitions ?? []);
        definitions.AddRange(unit.Definitions);
        if (native)
        {
            arguments.Add(input[0]);
        }

        string? runtime = null;
        string? standard = null;
        for (int i = native ? 1 : 0; i < input.Count; i++)
        {
            string arg = input[i];
            string flag = arg.StartsWith('-') || arg.StartsWith('/') ? arg[1..] : "";
            string Next() => ++i < input.Count ? input[i]
                : throw new InvalidOperationException($"Missing value for '{arg}' in '{unit.SourceFile}'.");

            // Drop output and dependency bookkeeping. Keep all other switches, including
            // target and compiler-specific flags that the IDE layer does not know about.
            if (flag is "Fo" or "Fd" or "sourceDependencies" or "scanDependencies")
            {
                Next();
                continue;
            }
            if (flag.StartsWith("Fo", StringComparison.Ordinal) || flag.StartsWith("Fd", StringComparison.Ordinal) ||
                flag is "showIncludes" or "FS")
            {
                continue;
            }
            if (native)
            {
                arguments.Add(arg);
                if (flag == "c" || BuildHostPlatform.Current.PathComparer.Equals(arg, unit.SourceFile))
                {
                    continue;
                }
            }

            if (flag.StartsWith('D'))
            {
                string definition = flag.Length == 1 ? Next() : flag[1..];
                if (native && flag.Length == 1)
                {
                    arguments.Add(definition);
                }
                definitions.Add(definition);
            }
            else if (native && (flag.StartsWith('I') || flag.StartsWith("external:I", StringComparison.Ordinal)))
            {
                // The native command keeps the search order. IDE paths come from the codemodel.
                if (flag is "I" or "external:I")
                {
                    arguments.Add(Next());
                }
            }
            else if (flag.StartsWith("std:", StringComparison.Ordinal))
            {
                standard = "/" + flag;
            }
            else if (flag is "MT" or "MD" or "MTd" or "MDd")
            {
                runtime = "/" + flag;
            }
            else
            {
                options.Add(arg);
            }
        }

        string? configuredRuntime = (settings?.Runtime ?? RuntimeLibrary) switch
        {
            "MultiThreaded" => "/MT",
            "MultiThreadedDebug" => "/MTd",
            "MultiThreadedDLL" => "/MD",
            "MultiThreadedDebugDLL" => "/MDd",
            _ => null
        };
        if ((runtime != null && configuredRuntime != null && runtime != configuredRuntime) ||
            (standard != null && settings?.Standard != null && standard != settings.Standard))
        {
            throw new InvalidOperationException($"CMake and backend disagree on the runtime or C++ mode for '{unit.SourceFile}'.");
        }
        if ((runtime ?? configuredRuntime) is string runtimeOption)
        {
            options.Add(runtimeOption);
        }
        if ((standard ?? settings?.Standard) is string standardOption)
        {
            options.Add(standardOption);
        }
        return unit with
        {
            Arguments = arguments.AsReadOnly(),
            Definitions = definitions.Distinct(StringComparer.Ordinal).ToArray(),
            CompileOptions = options.AsReadOnly()
        };
    }

    protected override IReadOnlyList<string> CreateArguments(CompileUnit unit)
    {
        if (!UsesClSyntax)
        {
            return PosixCompileOptions.CreateArguments(unit, []);
        }

        var args = new List<string> { CompilerPath };
        args.AddRange(unit.CompileOptions);
        args.AddRange(unit.Definitions.Select(definition => "/D" + definition));
        args.AddRange(unit.IncludeDirectories.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => "/I" + path));
        args.AddRange(unit.SystemIncludeDirectories.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => "/external:I" + path));
        args.Add("/c");
        args.Add(unit.SourceFile);
        return args.AsReadOnly();
    }
}
