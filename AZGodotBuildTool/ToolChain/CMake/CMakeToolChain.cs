using System.Text;
using System.Text.Json;

namespace AZGodotBuildTool;

internal abstract class CMakeToolChain(BuildTarget target) : BuildToolChain(target)
{
    public const string FormatName = "CMake";
    public override string BackendName => FormatName;
    public override IReadOnlyList<string> BackendAliases => ["CMakefile"];

    public abstract IReadOnlyList<string> ConfigureArguments(TargetRules rules);
    public abstract void WritePlatformSettings(StringBuilder cmake, TargetRules rules);
    public abstract void WriteToolChainSettings(StringBuilder cmake, NativeBuildPlan plan);
    public abstract void WriteLatestStandard(StringBuilder cmake, string name);
    public abstract ToolChainEnvironment ResolveEnvironment(CMakeFileApi.Reply reply, NativeBuildPlan plan);

    public override Preparation Prepare(GodotProject project, NativeBuildPlan plan, GodotCppSDK sdk, bool generateBindings)
    {
        if (Target != plan.Target)
        {
            throw new InvalidOperationException($"Toolchain for {Target.Feature} cannot prepare {plan.Target.Feature}.");
        }
        var map = new CMakeTargetMap();
        var file = CMakeProjectGenerator.WriteProject(project, plan, sdk, this, map);
        if (plan.Products.Count == 0 || !Target.IsNative)
        {
            return new Preparation(file);
        }

        string source = Path.GetDirectoryName(file)!;
        var args = ConfigureArguments(plan.TargetRules);
        var cache = new CMakeCache(project, Target, sdk, file, args);
        string build = cache.BuildDirectory;
        bool configure = CMakeFileApi.WriteQuery(build, cache.Fingerprint) || !cache.IsCurrent();
        CompilationModel model;
        while (true)
        {
            if (configure)
            {
                cache.Invalidate();
                CMakeExecutor.Run(project.Root, ["-S", source, "-B", build, .. args,
                    $"-DAZGODOTBUILDTOOL_GODOT_CPP={sdk.SourceDirectory}"]);
            }
            try
            {
                var reply = CMakeFileApi.ReadReply(build, source, Target, map, cache.Fingerprint);
                var environment = ResolveEnvironment(reply, plan);
                model = CMakeFileApi.CreateModel(source, build, plan, map, reply, environment);
                if (!configure && !cache.Matches(environment))
                {
                    configure = true;
                    continue;
                }
                cache.Record(environment);
                break;
            }
            catch (Exception e) when (e is JsonException or IOException or InvalidOperationException
                or KeyNotFoundException or ArgumentException or FormatException)
            {
                if (configure)
                {
                    throw new InvalidOperationException($"Invalid CMake data for {Target.Feature} in '{build}': {e.Message}", e);
                }
                // A stale, incomplete or corrupt reply may be recoverable. Retry exactly once.
                configure = true;
            }
        }

        if (generateBindings)
        {
            CMakeExecutor.Run(project.Root, "--build", build, "--config", Target.Configuration, "--target", "generate_bindings");
        }
        string database = Path.Combine(build, "compile_commands.json");
        return new Preparation(file, build, model, File.Exists(database) ? database : null);
    }

    public override void Build(GodotProject project, Preparation prepared)
    {
        if (prepared.Compilation?.Target != Target || prepared.BuildDirectory is not string build)
        {
            throw new InvalidOperationException($"No configured build for {Target.Feature}.");
        }
        string[] parallel = Environment.GetEnvironmentVariable("CMAKE_BUILD_PARALLEL_LEVEL") is null ? ["--parallel"] : [];
        CMakeExecutor.Run(project.Root, ["--build", build, "--config", Target.Configuration, .. parallel]);
    }

    public override void Clean(GodotProject project)
    {
        foreach (var build in CMakeCache.ConfiguredTrees(project, Target))
        {
            CMakeExecutor.Run(project.Root, "--build", build, "--config", Target.Configuration, "--target", "clean");
        }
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

    // CMake's mapping is also needed by header-only modules with no compile group.
    // A toolchain can supply its own Latest switch instead of using CMake's latest level.
    protected static void WriteStandardMappings(StringBuilder cmake, NativeBuildPlan plan, string? latestOption = null)
    {
        cmake.AppendLine("""
            set(_az_mode STANDARD)
            if(CMAKE_CXX_EXTENSIONS OR (NOT DEFINED CMAKE_CXX_EXTENSIONS AND CMAKE_CXX_EXTENSIONS_DEFAULT))
                set(_az_mode EXTENSION)
            endif()
            """);
        foreach (var standard in RequestedStandards(plan))
        {
            string option;
            if (standard != CppStandardVersion.Latest)
            {
                option = "${CMAKE_CXX" + StandardNumber(standard) + "_${_az_mode}_COMPILE_OPTION}";
            }
            else if (latestOption is not null)
            {
                option = latestOption;
            }
            else
            {
                cmake.AppendLine("""
                    set(_az_latest 0)
                    foreach(_az_feature IN LISTS CMAKE_CXX_COMPILE_FEATURES)
                        if(_az_feature MATCHES "^cxx_std_([0-9]+)$")
                            if(NOT CMAKE_MATCH_1 EQUAL 98 AND CMAKE_MATCH_1 GREATER _az_latest)
                                set(_az_latest ${CMAKE_MATCH_1})
                            endif()
                        endif()
                    endforeach()
                    if(_az_latest LESS 17)
                        message(FATAL_ERROR "Latest requires C++17 or newer")
                    endif()
                    """);
                option = "${CMAKE_CXX${_az_latest}_${_az_mode}_COMPILE_OPTION}";
            }
            cmake.AppendLine($"set(AZ_CXX_{CppCompileEnvironment.StandardKey(standard)} \"{option}\" CACHE INTERNAL \"\")");
        }
    }

    protected static string StandardMapping(CMakeFileApi.Reply reply, CppStandardVersion standard)
    {
        string key = "AZ_CXX_" + CppCompileEnvironment.StandardKey(standard);
        if (!reply.Cache.TryGetValue(key, out var option) || string.IsNullOrWhiteSpace(option))
        {
            throw new InvalidOperationException($"Missing C++ standard mapping '{key}' for {reply.CompilerId}.");
        }
        return option;
    }
}
