using System.Text;

namespace AZGodotBuildTool;

internal static class CMakeProjectGenerator
{
    public static string WriteProject(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir)
    {
        var target = plan.Target;
        var source = BuildPaths.CMakeDirectory(project, target);
        string config = target.Configuration;
        var cmake = new StringBuilder();
        string rootPath = Path.GetRelativePath(source, project.Root).Replace('\\', '/');
        cmake.AppendLine("cmake_minimum_required(VERSION 3.21)");
        cmake.AppendLine($"get_filename_component(AZGODOTBUILDTOOL_ROOT \"${{CMAKE_CURRENT_LIST_DIR}}/{rootPath}\" ABSOLUTE)");
        cmake.AppendLine($"set(AZGODOTBUILDTOOL_GODOT_CPP {ProjectPath(godotCppSourceDir)} CACHE PATH \"godot-cpp source directory\")");
        cmake.AppendLine($"set(CMAKE_BUILD_TYPE {config} CACHE STRING \"Build configuration\")");
        if (target.Platform == DesktopPlatform.MacOS)
        {
            cmake.AppendLine($"set(CMAKE_OSX_ARCHITECTURES {target.Architecture})");
        }
        if (target.Platform != DesktopPlatform.Windows)
        {
            cmake.AppendLine("set(CMAKE_EXPORT_COMPILE_COMMANDS ON)");
        }
        cmake.AppendLine("project(AzNative LANGUAGES CXX)");
        string toolchain = target.Platform switch
        {
            DesktopPlatform.Windows => "CMAKE_SYSTEM_NAME STREQUAL \"Windows\" AND CMAKE_CXX_COMPILER_ID STREQUAL \"MSVC\" AND CMAKE_VS_PLATFORM_NAME STREQUAL \"x64\"",
            DesktopPlatform.Linux => $"CMAKE_SYSTEM_NAME STREQUAL \"Linux\" AND CMAKE_SYSTEM_PROCESSOR MATCHES \"^{(target.Architecture == "arm64" ? "(aarch64|arm64)" : "(x86_64|amd64|AMD64)")}$\"",
            _ => "CMAKE_SYSTEM_NAME STREQUAL \"Darwin\""
        };
        cmake.AppendLine($"if(NOT ({toolchain}))\n    message(FATAL_ERROR \"This project targets {target.Key}. Select its native toolchain.\")\nendif()");
        if (plan.GlobalCompileEnvironment.UseStaticCrt)
        {
            cmake.AppendLine("set(CMAKE_MSVC_RUNTIME_LIBRARY MultiThreaded)");
        }
        cmake.AppendLine($"set(GODOTCPP_API_VERSION {project.ApiVersion} CACHE STRING \"\" FORCE)");
        string template = plan.TargetRules.GodotCppTarget;
        cmake.AppendLine($"set(GODOTCPP_TARGET {template} CACHE STRING \"\" FORCE)");
        var targetStandard = plan.GlobalCompileEnvironment.CppStandard;
        if (plan.Products.Count > 0)
        {
            WriteStandardChecks(cmake, plan);
            cmake.AppendLine("add_subdirectory(\"${AZGODOTBUILDTOOL_GODOT_CPP}\" godot-cpp)");
        }
        var configuredModules = new HashSet<NativeModule>();
        for (int i = 0; i < plan.Products.Count; i++)
        {
            var product = plan.Products[i];
            var id = product.TargetName;
            var link = plan.GetLinkEnvironment(product);
            var direct = new List<NativeModule>();
            var objects = new List<string>();
            for (int j = 0; j < product.Modules.Length; j++)
            {
                var module = product.Modules[j];
                var standard = plan.GetCompileEnvironment(module).CppStandard;
                if (standard == targetStandard)
                {
                    direct.Add(module);
                    continue;
                }

                var registration = plan.GetRegistrationSource(module);
                if (module.Sources.Count == 0 && registration is null)
                {
                    // Keep the IDE-only choice in the project fingerprint even when another module uses it.
                    cmake.AppendLine($"# {id} header-only module {j + 1}: {CppCompileEnvironment.StandardKey(standard)}");
                    continue;
                }

                // A shared module must be compiled with the export symbol of each consuming product.
                string name = $"_az_obj_{i + 1}_{j + 1}";
                cmake.AppendLine($"add_library({name} OBJECT");
                if (registration is not null)
                {
                    cmake.AppendLine($"    {ProjectPath(registration)}");
                }
                foreach (var file in module.Sources)
                {
                    cmake.AppendLine($"    {ProjectPath(file)}");
                }
                cmake.AppendLine(")");
                WriteStandard(cmake, name, standard, target.Platform);
                cmake.AppendLine($"set_target_properties({name} PROPERTIES POSITION_INDEPENDENT_CODE ON)");
                cmake.AppendLine($"string(MAKE_C_IDENTIFIER \"{id}_EXPORTS\" _az_export)");
                cmake.AppendLine($"target_compile_definitions({name} PRIVATE ${{_az_export}})");
                cmake.AppendLine($"target_link_libraries({name} PRIVATE godot::cpp)");
                cmake.AppendLine($"add_dependencies({name} generate_bindings)");
                objects.Add(name);
            }

            cmake.AppendLine($"add_library({id} SHARED");
            cmake.AppendLine($"    {ProjectPath(product.RegistrationFile(project, target))}");
            foreach (var module in direct)
            {
                if (plan.GetRegistrationSource(module) is string registrationSource)
                {
                    cmake.AppendLine($"    {ProjectPath(registrationSource)}");
                }
            }
            foreach (var file in direct.SelectMany(m => m.Sources))
            {
                cmake.AppendLine($"    {ProjectPath(file)}");
            }
            foreach (var name in objects)
            {
                cmake.AppendLine($"    $<TARGET_OBJECTS:{name}>");
            }
            cmake.AppendLine(")");
            WriteStandard(cmake, id, targetStandard, target.Platform);
            cmake.AppendLine($"target_link_libraries({id} PRIVATE godot::cpp");
            foreach (string file in link.LibraryFiles)
            {
                cmake.AppendLine($"    {ProjectPath(file)}");
            }
            foreach (string system in link.SystemLibraries)
            {
                cmake.AppendLine($"    {Quote(system)}");
            }
            cmake.AppendLine(")");
            foreach (var module in product.Modules)
            {
                if (!configuredModules.Add(module))
                {
                    continue;
                }
                var compile = plan.GetCompileEnvironment(module);
                List<string> sources = [.. module.Sources];
                if (plan.GetRegistrationSource(module) is string registrationSource)
                {
                    sources.Add(registrationSource);
                }
                WriteSourceIncludes(cmake, sources, compile.IncludeDirectories);
                if (sources.Count > 0 && compile.Definitions.Count > 0)
                {
                    cmake.AppendLine($"set_property(SOURCE {string.Join(' ', sources.Select(ProjectPath))} APPEND PROPERTY COMPILE_DEFINITIONS {string.Join(' ', compile.Definitions.Select(Quote))})");
                }
            }
            var binary = BuildPaths.StagedBinary(project, product, target);
            var stage = ProjectPath(Path.GetDirectoryName(binary)!);
            var suffix = config.ToUpperInvariant();
            cmake.AppendLine($"set_target_properties({id} PROPERTIES");
            cmake.AppendLine("    PREFIX \"\"");
            if (link.RuntimeSearchPath is string rpath)
            {
                cmake.AppendLine($"    BUILD_WITH_INSTALL_RPATH TRUE INSTALL_RPATH \"{rpath}\"");
            }
            cmake.AppendLine($"    OUTPUT_NAME {Quote(Path.GetFileNameWithoutExtension(binary))}");
            cmake.AppendLine($"    LIBRARY_OUTPUT_DIRECTORY_{suffix} {stage}");
            cmake.AppendLine($"    RUNTIME_OUTPUT_DIRECTORY_{suffix} {stage}");
            cmake.AppendLine($"    ARCHIVE_OUTPUT_DIRECTORY_{suffix} {stage}");
            cmake.AppendLine($"    PDB_OUTPUT_DIRECTORY_{suffix} {stage})");
            // Include transitive usage requirements from godot-cpp in the IDE code model.
            if (target.Platform == DesktopPlatform.Windows)
            {
                cmake.AppendLine($$"""
                file(GENERATE OUTPUT "${CMAKE_CURRENT_BINARY_DIR}/{{id}}-$<CONFIG>.index"
                    CONTENT "${CMAKE_VS_PLATFORM_TOOLSET}\n${CMAKE_VS_WINDOWS_TARGET_PLATFORM_VERSION}\n$<TARGET_PROPERTY:{{id}},INCLUDE_DIRECTORIES>\n$<TARGET_PROPERTY:{{id}},COMPILE_DEFINITIONS>\n"
                    TARGET {{id}})
                """);
            }
        }
        FileUtilities.WriteIfChanged(Path.Combine(source, "CMakeLists.txt"), cmake.ToString());
        return source;

        string ProjectPath(string path)
        {
            if (BuildHostPlatform.Current.Platform == DesktopPlatform.Windows && target.Platform != DesktopPlatform.Windows && path.StartsWith('/'))
            {
                return Quote(path);
            }
            string relative = Path.GetRelativePath(project.Root, path).Replace('\\', '/');
            if (Path.IsPathRooted(relative) || relative.StartsWith("../", StringComparison.Ordinal))
            {
                return Quote(path);
            }
            return "\"${AZGODOTBUILDTOOL_ROOT}/" + relative.Replace("$", "\\$").Replace("\"", "\\\"") + "\"";
        }

        void WriteSourceIncludes(StringBuilder output, List<string> sources, IEnumerable<string> includes)
        {
            if (sources.Count == 0)
            {
                return;
            }
            output.AppendLine("set_property(SOURCE");
            foreach (string file in sources)
            {
                output.AppendLine($"    {ProjectPath(file)}");
            }
            output.AppendLine("    APPEND PROPERTY INCLUDE_DIRECTORIES");
            foreach (string include in includes)
            {
                output.AppendLine($"    {ProjectPath(include)}");
            }
            output.AppendLine(")");
        }
    }

    private static string FixedStandard(CppStandardVersion standard) => standard switch
    {
        CppStandardVersion.Cpp17 => "17",
        CppStandardVersion.Cpp20 => "20",
        CppStandardVersion.Cpp23 => "23",
        _ => throw new InvalidOperationException($"Expected a fixed C++ standard, got {(int)standard}.")
    };

    private static void WriteStandard(StringBuilder cmake, string name, CppStandardVersion standard, DesktopPlatform platform)
    {
        if (standard == CppStandardVersion.Latest && platform == DesktopPlatform.Windows)
        {
            cmake.AppendLine($"target_compile_options({name} PRIVATE /std:c++latest)");
            return;
        }
        var version = standard == CppStandardVersion.Latest ? "${_az_latest}" : FixedStandard(standard);
        cmake.AppendLine($"set_target_properties({name} PROPERTIES CXX_STANDARD {version} CXX_STANDARD_REQUIRED ON)");
    }

    private static void WriteStandardChecks(StringBuilder cmake, NativeBuildPlan plan)
    {
        var requests = new Dictionary<CppStandardVersion, string>();
        foreach (var product in plan.Products)
        {
            requests.TryAdd(plan.GlobalCompileEnvironment.CppStandard, product.TargetName);
            foreach (var module in product.Modules)
            {
                requests.TryAdd(plan.GetCompileEnvironment(module).CppStandard, $"{product.TargetName}/{module.Name}");
            }
        }

        bool windows = plan.Target.Platform == DesktopPlatform.Windows;
        foreach (var (standard, owner) in requests)
        {
            if (standard != CppStandardVersion.Latest)
            {
                cmake.AppendLine($"if(NOT \"cxx_std_{FixedStandard(standard)}\" IN_LIST CMAKE_CXX_COMPILE_FEATURES)");
            }
            else if (windows)
            {
                cmake.AppendLine("""
                    include(CheckCXXCompilerFlag)
                    check_cxx_compiler_flag("/std:c++latest" AZ_HAS_CXX_LATEST)
                    if(NOT AZ_HAS_CXX_LATEST)
                    """);
            }
            else
            {
                // Resolve Latest on the target machine. The numeric suffix 98 predates 11.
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
                    """);
            }
            var error = $"{owner} requires {CppCompileEnvironment.StandardKey(standard)}";
            cmake.AppendLine($$"""    message(FATAL_ERROR {{Quote(error)}} " (compiler ${CMAKE_CXX_COMPILER_ID} ${CMAKE_CXX_COMPILER_VERSION}, CMake ${CMAKE_VERSION})")""");
            cmake.AppendLine("endif()");
        }

        if (windows)
        {
            WriteVisualStudioStandards(cmake, requests.Keys);
        }
    }

    private static void WriteVisualStudioStandards(StringBuilder cmake, IEnumerable<CppStandardVersion> standards)
    {
        // Use the compiler mapping selected by this CMake installation, independently of the four-line index.
        cmake.AppendLine("""
            set(_az_mode STANDARD)
            if(CMAKE_CXX_EXTENSIONS OR (NOT DEFINED CMAKE_CXX_EXTENSIONS AND CMAKE_CXX_EXTENSIONS_DEFAULT))
                set(_az_mode EXTENSION)
            endif()
            set(_az_standards "")
            """);
        foreach (var standard in standards)
        {
            string flag = standard == CppStandardVersion.Latest
                ? "/std:c++latest"
                : $"${{CMAKE_CXX{FixedStandard(standard)}_${{_az_mode}}_COMPILE_OPTION}}";
            cmake.AppendLine($"string(APPEND _az_standards \"{CppCompileEnvironment.StandardKey(standard)}={flag}\\n\")");
        }
        cmake.AppendLine("""
            string(REPLACE "=-std:" "=/std:" _az_standards "${_az_standards}")
            file(GENERATE OUTPUT "${CMAKE_CURRENT_BINARY_DIR}/AZGodotBuildTool-$<CONFIG>.cppstd"
                CONTENT "${_az_standards}" NEWLINE_STYLE CRLF)
            """);
    }

    private static string Quote(string value)
    {
        string delimiter = "=";
        while (value.Contains("]" + delimiter + "]", StringComparison.Ordinal))
        {
            delimiter += "=";
        }
        return $"[{delimiter}[{value.Replace('\\', '/')}]{delimiter}]";
    }
}
