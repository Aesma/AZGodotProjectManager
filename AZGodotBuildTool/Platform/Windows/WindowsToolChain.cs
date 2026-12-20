using System.Text;

namespace AZGodotBuildTool;

internal sealed class WindowsToolChain(BuildTarget target) : CMakeToolChain(target)
{
    public override IReadOnlyList<string> ConfigureArguments(TargetRules rules)
    {
        var windows = (WindowsTargetRules)rules;
        var args = new List<string> { "-A", "x64" };
        if (windows.Toolset is { } toolset)
        {
            args.AddRange(["-T", toolset]);
        }
        if (windows.SdkVersion is { } sdk)
        {
            args.Add($"-DCMAKE_SYSTEM_VERSION={sdk}");
        }
        return args;
    }

    public override void WritePlatformSettings(StringBuilder cmake, TargetRules rules) { }

    public override void WriteToolChainSettings(StringBuilder cmake, NativeBuildPlan plan)
    {
        var rules = (WindowsTargetRules)plan.TargetRules;
        if (rules.Compiler != "MSVC")
        {
            throw new InvalidOperationException($"Unsupported Windows compiler '{rules.Compiler}'.");
        }

        // The cache's CMAKE_GENERATOR_TOOLSET can be empty when a default was selected.
        cmake.AppendLine("""
            if(NOT (CMAKE_SYSTEM_NAME STREQUAL "Windows" AND CMAKE_CXX_COMPILER_ID STREQUAL "MSVC"
                    AND CMAKE_VS_PLATFORM_NAME STREQUAL "x64"))
                message(FATAL_ERROR "Windows x64 requires the MSVC toolchain and a Visual Studio generator.")
            endif()
            set(AZ_VC_TOOLSET "${CMAKE_VS_PLATFORM_TOOLSET}" CACHE INTERNAL "")
            set(AZ_WINDOWS_SDK "${CMAKE_VS_WINDOWS_TARGET_PLATFORM_VERSION}" CACHE INTERNAL "")
            """);
        string runtime = plan.GlobalCompileEnvironment.UseStaticCrt ? "MultiThreaded" : "MultiThreadedDLL";
        cmake.AppendLine($"set(CMAKE_MSVC_RUNTIME_LIBRARY {runtime})");
        if (RequestedStandards(plan).Contains(CppStandardVersion.Latest))
        {
            cmake.AppendLine("""
                include(CheckCXXCompilerFlag)
                check_cxx_compiler_flag("/std:c++latest" AZ_HAS_CXX_LATEST)
                if(NOT AZ_HAS_CXX_LATEST)
                    message(FATAL_ERROR "MSVC does not support /std:c++latest.")
                endif()
                """);
        }
        WriteStandardMappings(cmake, plan, "/std:c++latest");
    }

    public override void WriteLatestStandard(StringBuilder cmake, string name) =>
        cmake.AppendLine($"target_compile_options({name} PRIVATE /std:c++latest)");

    public override ToolChainEnvironment ResolveEnvironment(CMakeFileApi.Reply reply, NativeBuildPlan plan)
    {
        var rules = (WindowsTargetRules)plan.TargetRules;
        if (reply.CompilerId != rules.Compiler || reply.GeneratorPlatform != "x64" ||
            !reply.Generator.StartsWith("Visual Studio ", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Unexpected Windows toolchain: {reply.CompilerId}, {reply.Generator}, {reply.GeneratorPlatform}.");
        }

        string Required(string key)
        {
            if (!reply.Cache.TryGetValue(key, out string? value) || string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException($"CMake did not report '{key}' for {Target.Feature}.");
            }
            return value;
        }

        string toolset = Required("AZ_VC_TOOLSET");
        string sdk = Required("AZ_WINDOWS_SDK");
        if ((rules.Toolset != null && toolset != rules.Toolset) || (rules.SdkVersion != null && sdk != rules.SdkVersion))
        {
            throw new InvalidOperationException($"Selected VC toolset '{toolset}' and SDK '{sdk}' conflict with the requested Windows target.");
        }

        var standards = RequestedStandards(plan).ToDictionary(standard => standard, standard =>
        {
            string option = StandardMapping(reply, standard);
            if (option.StartsWith("-std:", StringComparison.Ordinal))
            {
                option = "/" + option[1..];
            }
            if (option != "/std:c++latest" && (standard == CppStandardVersion.Latest ||
                (option != $"/std:c++{StandardNumber(standard)}" && option != $"/std:c++{StandardNumber(standard)}preview")))
            {
                throw new InvalidOperationException($"Unexpected MSVC standard '{option}' for {standard}.");
            }
            return option;
        });
        return new WindowsToolChainEnvironment(reply.CompilerId, reply.CompilerPath, reply.CompilerVersion, reply.Generator,
            toolset, sdk, Required("CMAKE_LINKER"), standards.AsReadOnly());
    }
}
