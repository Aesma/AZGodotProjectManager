using System.Text;

namespace AZGodotBuildTool;

// ModuleRules and deployment paths need a concrete architecture before we can write the real targets.
internal static class CMakeToolChainProbe
{
    public static CMakeFileApi.Reply Detect(GodotProject project, CMakeToolChain chain, IReadOnlyList<string> arguments)
    {
        string key = CMakeCache.Identity(project, chain.Target, arguments, probe: true);
        string source = Path.Combine(project.BuildDirectory, "probe", key);
        string file = Path.Combine(source, "CMakeLists.txt");
        var cmake = new StringBuilder();
        cmake.AppendLine("cmake_minimum_required(VERSION 3.21)");
        var rules = BuildPlatform.Get(chain.Target.Platform).CreateTargetRules(chain.Target);
        WriteConfiguration(cmake, chain, rules, probe: true);
        FileUtilities.WriteIfChanged(file, cmake.ToString());
        var cache = new CMakeCache(Path.Combine(source, "build"), file);
        return chain.Configure(project, cache, source, arguments, new CMakeTargetMap(), reply => reply);
    }

    public static void WriteConfiguration(StringBuilder cmake, CMakeToolChain chain, TargetRules rules, bool probe)
    {
        var target = rules.Target;
        cmake.AppendLine($$"""
            get_property(_az_multi GLOBAL PROPERTY GENERATOR_IS_MULTI_CONFIG)
            if(NOT _az_multi)
                set(CMAKE_BUILD_TYPE {{target.Configuration}} CACHE STRING "Build configuration")
            endif()
            """);
        chain.WritePlatformSettings(cmake, rules);
        cmake.AppendLine("project(AzNative LANGUAGES CXX)");
        cmake.AppendLine($$"""
            if(NOT CMAKE_SYSTEM_NAME STREQUAL "{{chain.SystemName}}")
                message(FATAL_ERROR "Expected {{chain.SystemName}}, toolchain targets ${CMAKE_SYSTEM_NAME}. Check --platform and --toolchain-file.")
            endif()
            set(AZ_TARGET_SYSTEM "${CMAKE_SYSTEM_NAME}" CACHE INTERNAL "")
            set(AZ_TARGET_PROCESSOR "${CMAKE_SYSTEM_PROCESSOR}" CACHE INTERNAL "")
            set(AZ_SIMULATE_ID "${CMAKE_CXX_SIMULATE_ID}" CACHE INTERNAL "")
            set(AZ_COMPILER_FRONTEND "${CMAKE_CXX_COMPILER_FRONTEND_VARIANT}" CACHE INTERNAL "")
            if(NOT AZ_COMPILER_FRONTEND)
                set(AZ_COMPILER_FRONTEND "${CMAKE_CXX_COMPILER_ID}" CACHE INTERNAL "")
            endif()
            """);
        chain.WriteToolChainSettings(cmake, rules);
        WriteArchitecture(cmake, target);
        if (!probe)
        {
            cmake.AppendLine($$"""
                if(NOT AZ_TARGET_ARCH STREQUAL "{{target.Architecture}}")
                    message(FATAL_ERROR "Expected {{target.Architecture}}, compiler targets ${AZ_TARGET_ARCH}. Check --arch and --toolchain-file.")
                endif()
                """);
        }
    }

    private static void WriteArchitecture(StringBuilder cmake, BuildTarget target)
    {
        // Some CMake versions only report the host processor. Verify an unknown target with a
        // compile-only test, never by running a program built for a different machine.
        cmake.AppendLine("""
            string(TOLOWER "${CMAKE_CXX_COMPILER_ARCHITECTURE_ID}" _az_arch_id)
            if(_az_arch_id MATCHES ";")
                message(FATAL_ERROR "Expected a single target architecture, got ${_az_arch_id}")
            endif()
            set(_az_arch "")
            """);
        var architectures = BuildPlatform.Get(target.Platform).Architectures;
        foreach (var arch in architectures)
        {
            string aliases = string.Join('|', arch.Aliases.Select(value => value.ToLowerInvariant()));
            cmake.AppendLine($"if(_az_arch_id MATCHES \"^({aliases})$\")");
            cmake.AppendLine($"    set(_az_arch {arch})");
            cmake.AppendLine("endif()");
        }
        cmake.AppendLine("""
            function(_az_probe_arch)
                include(CheckCXXSourceCompiles)
                set(CMAKE_TRY_COMPILE_TARGET_TYPE STATIC_LIBRARY)
                set(CMAKE_REQUIRED_QUIET TRUE)
            """);
        foreach (var arch in architectures)
        {
            cmake.AppendLine($$"""
                    check_cxx_source_compiles("#if !({{arch.CompilerTest}})\n#error architecture\n#endif\nstatic_assert(sizeof(void*) * 8 == {{arch.Bits}}, \"width\");" _az_is_{{arch}})
                    if(_az_is_{{arch}})
                        set(_az_arch {{arch}} PARENT_SCOPE)
                        return()
                    endif()
                """);
        }
        cmake.AppendLine("""
            endfunction()
            if(NOT _az_arch AND NOT _az_arch_id)
                _az_probe_arch()
            endif()
            if(NOT _az_arch)
                message(FATAL_ERROR "Cannot resolve compiler architecture (id=${_az_arch_id}, target=${CMAKE_CXX_COMPILER_TARGET}, processor=${CMAKE_SYSTEM_PROCESSOR}).")
            endif()
            set(AZ_TARGET_ARCH "${_az_arch}" CACHE INTERNAL "")
            """);
    }
}
