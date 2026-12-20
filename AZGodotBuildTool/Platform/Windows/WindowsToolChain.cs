using System.Text;

namespace AZGodotBuildTool;

internal sealed class WindowsToolChain(BuildTarget target) : CMakeToolChain(target)
{
    public override string SystemName => "Windows";

    protected override string CompilerDriver(string requested) =>
        requested.Equals("MSVC", StringComparison.OrdinalIgnoreCase) ? "cl" : PosixCompileOptions.Driver(requested);

    public override IEnumerable<string> PlatformArguments(TargetRules rules, CMakeCapabilities.Generator? generator)
    {
        var request = Target.Request;
        bool visualStudio = generator?.Name.StartsWith("Visual Studio ", StringComparison.Ordinal) == true;
        if (request.ExplicitArchitecture && visualStudio && generator!.PlatformSupport)
        {
            string platform = BuildPlatform.Get(Target.Platform).ProjectGenerator.ArchitectureName(Target.Architecture);
            if (generator.SupportedPlatforms is { Length: > 0 } supported && !supported.Contains(platform, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Generator '{generator.Name}' does not support platform '{platform}'.");
            }
            yield return "-A";
            yield return platform;
        }

        if (request.Compiler is string compiler)
        {
            // VS selects its compiler through the platform toolset, not CMAKE_CXX_COMPILER.
            if (!visualStudio)
            {
                yield return CompilerArgument(compiler);
            }
            else if (request.Toolset is null && generator!.ToolsetSupport &&
                (Path.GetFileNameWithoutExtension(compiler).Equals("clang-cl", StringComparison.OrdinalIgnoreCase) ||
                 compiler.Equals("Clang", StringComparison.OrdinalIgnoreCase)))
            {
                yield return "-T";
                yield return "ClangCL";
            }
        }

        if (((WindowsTargetRules)rules).SdkVersion is string sdk)
        {
            yield return $"-DCMAKE_SYSTEM_VERSION={sdk}";
        }
    }

    protected override void ValidateCompiler(string requested, CMakeFileApi.Reply reply)
    {
        string driver = Path.GetFileNameWithoutExtension(requested);
        bool cl = driver.Equals("cl", StringComparison.OrdinalIgnoreCase) || driver.Equals("MSVC", StringComparison.OrdinalIgnoreCase);
        bool clangCl = driver.Equals("clang-cl", StringComparison.OrdinalIgnoreCase) ||
            (requested.Equals("Clang", StringComparison.OrdinalIgnoreCase) &&
             reply.Generator.StartsWith("Visual Studio ", StringComparison.Ordinal));
        if (cl || clangCl)
        {
            if (reply.CompilerId != (clangCl ? "Clang" : "MSVC") || reply.CompilerFrontend != "MSVC")
            {
                throw new InvalidOperationException(
                    $"Requested '{requested}', CMake selected '{reply.CompilerPath}' ({reply.CompilerId}, {reply.CompilerFrontend} frontend).");
            }
            if (Path.GetFileName(requested) == requested)
            {
                return;
            }
        }
        base.ValidateCompiler(requested, reply);
    }

    public override void WriteToolChainSettings(StringBuilder cmake, TargetRules rules)
    {
        // CMAKE_GENERATOR_TOOLSET can be empty even when VS selected a default toolset.
        cmake.AppendLine("""
            set(AZ_GENERATOR_PLATFORM "${CMAKE_VS_PLATFORM_NAME}" CACHE INTERNAL "")
            set(AZ_VS_VERSION "${CMAKE_VS_VERSION_BUILD_NUMBER}" CACHE INTERNAL "")
            set(AZ_VC_TOOLSET "${CMAKE_VS_PLATFORM_TOOLSET}" CACHE INTERNAL "")
            set(AZ_VC_TOOLSET_VERSION "${CMAKE_VS_PLATFORM_TOOLSET_VERSION}" CACHE INTERNAL "")
            set(AZ_WINDOWS_SDK "${CMAKE_VS_WINDOWS_TARGET_PLATFORM_VERSION}" CACHE INTERNAL "")
            """);
        if (((WindowsTargetRules)rules).UseStaticCrt is bool useStatic)
        {
            cmake.AppendLine("""
                if(NOT (MSVC OR CMAKE_CXX_SIMULATE_ID STREQUAL "MSVC"))
                    message(FATAL_ERROR "The requested Windows CRT option requires an MSVC-compatible ABI.")
                endif()
                """);
            cmake.AppendLine($"set(CMAKE_MSVC_RUNTIME_LIBRARY {(useStatic ? "MultiThreaded" : "MultiThreadedDLL")})");
        }
    }

    public override void WriteSdkSettings(StringBuilder cmake, TargetRules rules)
    {
        // godot-cpp initializes the CRT setting in add_subdirectory. Compare effective,
        // per-configuration values rather than the unevaluated generator expressions.
        cmake.AppendLine("""
            if(MSVC OR CMAKE_CXX_SIMULATE_ID STREQUAL "MSVC")
                file(GENERATE OUTPUT "${CMAKE_CURRENT_BINARY_DIR}/az-crt-$<CONFIG>.txt"
                    CONTENT "${CMAKE_MSVC_RUNTIME_LIBRARY}|$<TARGET_GENEX_EVAL:godot-cpp,$<TARGET_PROPERTY:godot-cpp,MSVC_RUNTIME_LIBRARY>>")
            endif()
            """);
    }

    public override ToolChainEnvironment ResolveEnvironment(CMakeFileApi.Reply reply, NativeBuildPlan plan)
    {
        string? Optional(string key) => reply.Cache.GetValueOrDefault(key) is { Length: > 0 } value ? value : null;
        string? toolset = Optional("AZ_VC_TOOLSET");
        string? sdk = Optional("AZ_WINDOWS_SDK");
        string? version = Optional("AZ_VS_VERSION");
        var rules = (WindowsTargetRules)plan.TargetRules;
        if (reply.Generator.StartsWith("Visual Studio ", StringComparison.Ordinal))
        {
            string? expected = Target.Request.Toolset?.Split(',')[0];
            if (!string.IsNullOrEmpty(expected) && !expected.Contains('=') &&
                !expected.Equals(toolset, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Requested VS toolset '{expected}', CMake selected '{toolset}'.");
            }
            if (version is null && reply.Generator.Split(' ') is [_, _, var major, ..] && int.TryParse(major, out _))
            {
                version = major;
            }
        }
        if (rules.SdkVersion is string requested && sdk != requested)
        {
            throw new InvalidOperationException($"Requested Windows SDK '{requested}', CMake reported '{sdk}'.");
        }

        string? runtime = null;
        if (reply.CompilerId == "MSVC" || reply.SimulateId == "MSVC")
        {
            var crt = File.ReadAllText(Path.Combine(reply.BuildDirectory, $"az-crt-{Target.Configuration}.txt")).Split('|');
            if (crt.Length != 2 || crt[0] != crt[1])
            {
                throw new InvalidOperationException($"Windows CRT mismatch between project and godot-cpp for {Target.Feature} ({string.Join(", ", crt)}).");
            }
            runtime = crt[0].Length > 0 ? crt[0] : null;
        }
        return new WindowsToolChainEnvironment(reply.GetSettings(plan), version, toolset, Optional("AZ_VC_TOOLSET_VERSION"), sdk, runtime);
    }
}
