using System.Text;
using System.Text.Json;

namespace AZGodotBuildTool;

internal abstract class CMakeToolChain(BuildTarget target) : BuildToolChain(target)
{
    public const string FormatName = "CMake";
    public override string BackendName => FormatName;
    public override IReadOnlyList<string> BackendAliases => ["CMakefile"];
    public abstract string SystemName { get; }

    public virtual void WritePlatformSettings(StringBuilder cmake, TargetRules rules) { }
    public virtual void WriteToolChainSettings(StringBuilder cmake, TargetRules rules) { }
    public virtual void WriteSdkSettings(StringBuilder cmake, TargetRules rules) { }
    public abstract ToolChainEnvironment ResolveEnvironment(CMakeFileApi.Reply reply, NativeBuildPlan plan);

    public override BuildTarget ResolveTarget(GodotProject project, bool backendOnly, bool probe)
    {
        if (backendOnly && !Target.IsNative && !Target.Request.HasSelection &&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CMAKE_TOOLCHAIN_FILE")))
        {
            return Target with { ExportOnly = true };
        }
        if (!probe || Target.Request.ExplicitArchitecture)
        {
            return Target;
        }
        var platform = BuildPlatform.Get(Target.Platform);
        var reply = CMakeToolChainProbe.Detect(project, this, ConfigureArguments(platform.CreateTargetRules(Target)));
        var resolved = Target with { Architecture = reply.TargetArchitecture };
        platform.ValidateTarget(resolved);
        return resolved;
    }

    private IReadOnlyList<string> ConfigureArguments(TargetRules rules)
    {
        var request = rules.Request;
        var generator = CMakeCapabilities.Resolve(request);
        var arguments = new List<string>();
        if (request.Generator != null)
        {
            arguments.AddRange(["-G", request.Generator]);
        }
        if (request.Toolset != null)
        {
            arguments.AddRange(["-T", request.Toolset]);
        }
        if (request.ToolchainFile != null)
        {
            arguments.AddRange(["--toolchain", request.ToolchainFile]);
        }
        arguments.AddRange(PlatformArguments(rules, generator));
        return arguments;
    }

    public virtual IEnumerable<string> PlatformArguments(TargetRules rules, CMakeCapabilities.Generator? generator)
    {
        if (rules.Request.Compiler is string compiler)
        {
            yield return CompilerArgument(compiler);
        }
    }

    protected virtual string CompilerDriver(string requested) => requested;

    protected string CompilerArgument(string compiler) => $"-DCMAKE_CXX_COMPILER={CompilerDriver(compiler)}";

    protected virtual void ValidateCompiler(string requested, CMakeFileApi.Reply reply)
    {
        var comparer = BuildHostPlatform.Current.PathComparer;
        string driver = CompilerDriver(requested);
        string executable = Path.GetFileName(reply.CompilerPath);
        bool matches = Path.IsPathFullyQualified(requested)
            ? !string.IsNullOrEmpty(reply.CompilerPath) && comparer.Equals(Path.GetFullPath(requested), Path.GetFullPath(reply.CompilerPath))
            : comparer.Equals(executable, driver) || comparer.Equals(executable, driver + BuildHostPlatform.Current.ExecutableSuffix);
        if (!matches)
        {
            throw new InvalidOperationException($"Requested compiler '{requested}', CMake selected '{reply.CompilerPath}' ({reply.CompilerId}). Check --generator and --toolset.");
        }
    }

    public override Preparation Prepare(GodotProject project, NativeBuildPlan plan, GodotCppSDK sdk, bool generateBindings,
        bool requireModel = false)
    {
        if (Target != plan.Target)
        {
            throw new InvalidOperationException($"Toolchain for {Target.Feature} cannot prepare {plan.Target.Feature}.");
        }
        bool export = Target.ExportOnly || plan.Products.Count == 0;
        var args = export ? [] : ConfigureArguments(plan.TargetRules);
        string key = export ? "export" : CMakeCache.Identity(project, Target, args);
        var map = new CMakeTargetMap();
        string file = CMakeProjectGenerator.WriteProject(project, plan, sdk, this, map, key);
        if (export)
        {
            return new Preparation(file);
        }

        string source = Path.GetDirectoryName(file)!;
        string build = Path.Combine(BuildPaths.NativeDirectory(project, Target), key);
        var cache = new CMakeCache(build, file, sdk);
        var prepared = Configure(project, cache, source, [.. args, $"-DAZGODOTBUILDTOOL_GODOT_CPP={sdk.SourceDirectory}"], map, reply =>
        {
            string sdkPlatform = Path.Combine(build, $"az-platform-{Target.Configuration}.txt");
            if (File.Exists(sdkPlatform) && File.ReadAllText(sdkPlatform).Trim() != Target.PlatformName)
            {
                throw new InvalidOperationException($"godot-cpp platform does not match {Target.PlatformName}.");
            }
            var sdkSettings = new GodotCppSDK.BuildSettings(
                reply.Cache.GetValueOrDefault("GODOTCPP_PRECISION", "single"),
                reply.Cache.GetValueOrDefault("GODOTCPP_THREADS", "ON").ToUpperInvariant() is "ON" or "1" or "TRUE" or "YES");
            var environment = ResolveEnvironment(reply, plan);
            var artifacts = CMakeFileApi.RuntimeArtifacts(reply, map);
            var model = requireModel ? CMakeFileApi.CreateModel(source, build, plan, map, reply, environment) : null;
            string database = Path.Combine(build, "compile_commands.json");
            Console.WriteLine($"Toolchain: {reply.Generator}, {reply.CompilerId} {reply.CompilerVersion} ({reply.CompilerPath}), {reply.TargetArchitecture}");
            return new Preparation(file, build, model, File.Exists(database) ? database : null, artifacts, reply.MultiConfig, sdkSettings);
        });
        CMakeCache.Select(project, Target, key);
        if (generateBindings)
        {
            BuildTree(project, build, prepared.MultiConfig, "--target", "generate_bindings");
        }
        return prepared;
    }

    internal T Configure<T>(GodotProject project, CMakeCache cache, string source, IReadOnlyList<string> args,
        CMakeTargetMap map, Func<CMakeFileApi.Reply, T> read)
    {
        string build = cache.BuildDirectory;
        bool configure = CMakeFileApi.WriteQuery(build, cache.Fingerprint) || !cache.IsCurrent();
        while (true)
        {
            if (configure)
            {
                cache.Invalidate();
                CMakeExecutor.Run(project.Root, ["-S", source, "-B", build, .. args]);
            }
            try
            {
                var reply = CMakeFileApi.ReadReply(build, source, Target, map, cache.Fingerprint);
                if (!configure && !cache.Matches(reply))
                {
                    configure = true;
                    continue;
                }
                if (reply.TargetSystem != SystemName || Target.Request.Generator is string name && reply.Generator != name)
                {
                    throw new InvalidOperationException($"Unexpected CMake target {reply.TargetSystem}, generator {reply.Generator}.");
                }
                if (Target.Request.Compiler is string compiler)
                {
                    ValidateCompiler(compiler, reply);
                }
                var result = read(reply);
                cache.Record(reply);
                return result;
            }
            catch (Exception e) when (e is JsonException or IOException or InvalidOperationException
                or KeyNotFoundException or ArgumentException or FormatException)
            {
                if (configure)
                {
                    throw new InvalidOperationException($"Invalid CMake data for {Target.Feature} in '{build}': {e.Message}", e);
                }
                configure = true;
            }
        }
    }

    private void BuildTree(GodotProject project, string build, bool multiConfig, params string[] options)
    {
        string[] config = multiConfig ? ["--config", Target.Configuration] : [];
        CMakeExecutor.Run(project.Root, ["--build", build, .. config, .. options]);
    }

    public override void Build(GodotProject project, Preparation prepared)
    {
        if (prepared.Artifacts == null || prepared.BuildDirectory is not string build)
        {
            throw new InvalidOperationException($"No configured build for {Target.Feature}.");
        }
        string[] parallel = Environment.GetEnvironmentVariable("CMAKE_BUILD_PARALLEL_LEVEL") is null ? ["--parallel"] : [];
        BuildTree(project, build, prepared.MultiConfig, parallel);
    }

    public override BuildTarget ResolveCleanTarget(GodotProject project) =>
        CMakeCache.Selected(project, Target) is { } selected ? Target with { Architecture = selected.Architecture } : Target;

    public override bool Clean(GodotProject project)
    {
        bool scoped = CMakeCache.IsScoped(Target);
        string? selected = scoped ? CMakeCache.Selected(project, Target)?.Key : null;
        foreach (var build in CMakeCache.ConfiguredTrees(project, Target))
        {
            if (!scoped || Path.GetFileName(build) == selected)
            {
                CMakeExecutor.Run(project.Root, "--build", build, "--config", Target.Configuration, "--target", "clean");
            }
        }
        string owner = BuildPaths.DeploymentOwner(project, Target);
        return !scoped || selected != null && File.Exists(owner) && File.ReadLines(owner).FirstOrDefault() == selected;
    }

    public static string Quote(string value)
    {
        string delimiter = "=";
        while (value.Contains("]" + delimiter + "]", StringComparison.Ordinal))
        {
            delimiter += "=";
        }
        return $"[{delimiter}[{value}]{delimiter}]";
    }

    public static IReadOnlyList<CppStandardVersion> RequestedStandards(NativeBuildPlan plan) =>
        plan.Products.SelectMany(product => product.Modules.Select(module =>
            plan.GetCompileEnvironment(product, module).CppStandard).Prepend(plan.GetCompileEnvironment(product).CppStandard))
            .Distinct().ToArray();

    public static int StandardNumber(CppStandardVersion standard) => standard switch
    {
        CppStandardVersion.Cpp17 => 17,
        CppStandardVersion.Cpp20 => 20,
        CppStandardVersion.Cpp23 => 23,
        _ => throw new InvalidOperationException($"Expected a fixed C++ standard, got {(int)standard}.")
    };

    // Retain CMake's mapping for header-only modules that have no compile command.
    public static void WriteStandardMappings(StringBuilder cmake, NativeBuildPlan plan)
    {
        cmake.AppendLine("""
            set(_az_mode STANDARD)
            if(CMAKE_CXX_EXTENSIONS OR (NOT DEFINED CMAKE_CXX_EXTENSIONS AND CMAKE_CXX_EXTENSIONS_DEFAULT))
                set(_az_mode EXTENSION)
            endif()
            """);
        foreach (var standard in RequestedStandards(plan))
        {
            string level;
            if (standard == CppStandardVersion.Latest)
            {
                cmake.AppendLine("""
                    set(_az_latest "${CMAKE_CXX_STANDARD_LATEST}")
                    if(NOT _az_latest)
                        set(_az_latest 0)
                        foreach(_az_feature IN LISTS CMAKE_CXX_COMPILE_FEATURES)
                            if(_az_feature MATCHES "^cxx_std_([0-9]+)$")
                                if(NOT CMAKE_MATCH_1 EQUAL 98 AND CMAKE_MATCH_1 GREATER _az_latest)
                                    set(_az_latest ${CMAKE_MATCH_1})
                                endif()
                            endif()
                        endforeach()
                    endif()
                    if(_az_latest LESS 17 OR _az_latest EQUAL 98)
                        message(FATAL_ERROR "Latest requires C++17 or newer")
                    endif()
                    """);
                level = "${_az_latest}";
            }
            else
            {
                level = StandardNumber(standard).ToString();
            }
            string option = "${CMAKE_CXX" + level + "_${_az_mode}_COMPILE_OPTION}";
            cmake.AppendLine($"set(AZ_CXX_{CppCompileEnvironment.StandardKey(standard)} \"{option}\" CACHE INTERNAL \"\")");
        }
    }
}
