using System.Text;

namespace AZGodotBuildTool;

internal static class CMakeProjectGenerator
{
    public static string WriteProject(GodotProject project, NativeBuildPlan plan, GodotCppSDK sdk,
        CMakeToolChain toolChain, CMakeTargetMap targetMap, string identity)
    {
        var target = plan.Target;
        var source = BuildPaths.CMakeDirectory(project, target, identity);
        var paths = BuildPlatform.Get(target.Platform).Paths;
        var cmake = new StringBuilder();
        string root = Path.GetRelativePath(source, project.Root).Replace('\\', '/');
        cmake.AppendLine("cmake_minimum_required(VERSION 3.21)");
        cmake.AppendLine($"get_filename_component(AZGODOTBUILDTOOL_ROOT \"${{CMAKE_CURRENT_LIST_DIR}}/{root}\" ABSOLUTE)");
        cmake.AppendLine($"set(AZGODOTBUILDTOOL_GODOT_CPP {CMakeToolChain.Quote(sdk.SourceDirectory.Replace('\\', '/'))} CACHE PATH \"godot-cpp source directory\")");
        CMakeToolChainProbe.WriteConfiguration(cmake, toolChain, plan.TargetRules, probe: false);
        cmake.AppendLine("set(CMAKE_EXPORT_COMPILE_COMMANDS ON)");
        CMakeToolChain.WriteStandardMappings(cmake, plan);
        cmake.AppendLine($"set(GODOTCPP_API_VERSION {project.ApiVersion} CACHE STRING \"\" FORCE)");
        cmake.AppendLine($"set(GODOTCPP_TARGET {plan.TargetRules.GodotCppTarget} CACHE STRING \"\" FORCE)");
        if (plan.Products.Count != 0)
        {
            foreach (var standard in CMakeToolChain.RequestedStandards(plan))
            {
                if (standard == CppStandardVersion.Latest)
                {
                    continue;
                }
                var feature = "cxx_std_" + CMakeToolChain.StandardNumber(standard);
                cmake.AppendLine($"if(NOT \"{feature}\" IN_LIST CMAKE_CXX_COMPILE_FEATURES)");
                cmake.AppendLine($"    message(FATAL_ERROR \"{target.Feature} requires {feature} (${{CMAKE_CXX_COMPILER_ID}} ${{CMAKE_CXX_COMPILER_VERSION}})\")");
                cmake.AppendLine("endif()");
            }
            cmake.AppendLine("add_subdirectory(\"${AZGODOTBUILDTOOL_GODOT_CPP}\" godot-cpp)");
            toolChain.WriteSdkSettings(cmake, plan.TargetRules);
            cmake.AppendLine("""
                get_target_property(_az_sdk_platform godot-cpp GODOTCPP_PLATFORM)
                if(_az_sdk_platform)
                    file(GENERATE OUTPUT "${CMAKE_CURRENT_BINARY_DIR}/az-platform-$<CONFIG>.txt" CONTENT "${_az_sdk_platform}")
                endif()
                get_target_property(_az_sdk_arch godot-cpp GODOTCPP_ARCH)
                if(_az_sdk_arch AND NOT _az_sdk_arch STREQUAL AZ_TARGET_ARCH)
                    message(FATAL_ERROR "godot-cpp architecture ${_az_sdk_arch} conflicts with ${AZ_TARGET_ARCH}")
                endif()
                """);
        }

        // SOURCE properties in a single CMake directory would leak between consuming
        // binaries. Compile each module in its product's own target instead.
        foreach (var product in plan.Products)
        {
            var id = product.TargetName;
            var compile = plan.GetCompileEnvironment(product);
            var link = plan.GetLinkEnvironment(product);
            var objects = new List<string>();
            foreach (var module in product.Modules)
            {
                if (!plan.IsActive(module))
                {
                    throw new InvalidOperationException($"Inactive module '{module.Name}' in {product.TargetName} ({target.Type}).");
                }
                var environment = plan.GetCompileEnvironment(product, module);
                var sources = new List<string>(module.Sources);
                if (plan.GetRegistrationSource(module) is string generated)
                {
                    sources.Add(generated);
                }
                if (sources.Count == 0)
                {
                    continue;
                }
                var name = $"_az_obj_{objects.Count}_{id}";
                var mapped = targetMap.Add(name, product, "OBJECT_LIBRARY");
                cmake.AppendLine($"add_library({name} OBJECT");
                foreach (var file in sources)
                {
                    mapped.Sources.Add(file, module);
                    cmake.AppendLine($"    {ProjectPath(file)}");
                }
                cmake.AppendLine(")");
                cmake.AppendLine($"set_target_properties({name} PROPERTIES POSITION_INDEPENDENT_CODE ON)");
                WriteCompileSettings(name, environment);
                cmake.AppendLine($"target_compile_definitions({name} PRIVATE {environment.ExportDefinition})");
                cmake.AppendLine($"target_link_libraries({name} PRIVATE godot::cpp)");
                cmake.AppendLine($"add_dependencies({name} generate_bindings)");
                objects.Add(name);
            }

            string entry = product.RegistrationFile(project, target);
            targetMap.Add(id, product, "SHARED_LIBRARY").Sources.Add(entry, null);
            cmake.AppendLine($"add_library({id} SHARED");
            cmake.AppendLine($"    {ProjectPath(entry)}");
            foreach (var name in objects)
            {
                cmake.AppendLine($"    $<TARGET_OBJECTS:{name}>");
            }
            cmake.AppendLine(")");
            WriteCompileSettings(id, compile);
            cmake.AppendLine($"set_target_properties({id} PROPERTIES DEFINE_SYMBOL {compile.ExportDefinition})");
            cmake.AppendLine($"target_link_libraries({id} PRIVATE godot::cpp");
            foreach (string file in link.LibraryFiles)
            {
                cmake.AppendLine($"    {ProjectPath(file)}");
            }
            foreach (string system in link.SystemLibraries)
            {
                cmake.AppendLine($"    {CMakeToolChain.Quote(system)}");
            }
            cmake.AppendLine(")");
            string binary = product.Owner.BinaryName(target);
            var output = $"\"${{CMAKE_CURRENT_BINARY_DIR}}/out/{id}\"";
            var suffix = target.Configuration.ToUpperInvariant();
            cmake.AppendLine($"set_target_properties({id} PROPERTIES");
            cmake.AppendLine("    PREFIX \"\"");
            if (link.RuntimeSearchPaths.Count != 0)
            {
                cmake.AppendLine($"    BUILD_WITH_INSTALL_RPATH TRUE INSTALL_RPATH {CMakeToolChain.Quote(string.Join(';', link.RuntimeSearchPaths))}");
            }
            cmake.AppendLine($"    OUTPUT_NAME {CMakeToolChain.Quote(Path.GetFileNameWithoutExtension(binary))}");
            cmake.AppendLine($"    LIBRARY_OUTPUT_DIRECTORY_{suffix} {output}");
            cmake.AppendLine($"    RUNTIME_OUTPUT_DIRECTORY_{suffix} {output}");
            cmake.AppendLine($"    ARCHIVE_OUTPUT_DIRECTORY_{suffix} {output}");
            cmake.AppendLine($"    PDB_OUTPUT_DIRECTORY_{suffix} {output})");
        }
        var fileName = Path.Combine(source, "CMakeLists.txt");
        FileUtilities.WriteIfChanged(fileName, cmake.ToString());
        return fileName;

        string ProjectPath(string path)
        {
            if (paths.IsForeignAbsolute(path))
            {
                return CMakeToolChain.Quote(path.Replace('\\', '/'));
            }
            string relative = Path.GetRelativePath(project.Root, path).Replace('\\', '/');
            if (Path.IsPathRooted(relative) || relative.StartsWith("../", StringComparison.Ordinal))
            {
                return CMakeToolChain.Quote(path.Replace('\\', '/'));
            }
            return "\"${AZGODOTBUILDTOOL_ROOT}/" + relative.Replace("$", "\\$").Replace("\"", "\\\"") + "\"";
        }

        void WriteCompileSettings(string name, CppCompileEnvironment environment)
        {
            if (environment.CppStandard == CppStandardVersion.Latest)
            {
                cmake.AppendLine($"set_target_properties({name} PROPERTIES CXX_STANDARD ${{_az_latest}} CXX_STANDARD_REQUIRED ON)");
            }
            else
            {
                var version = CMakeToolChain.StandardNumber(environment.CppStandard);
                cmake.AppendLine($"set_target_properties({name} PROPERTIES CXX_STANDARD {version} CXX_STANDARD_REQUIRED ON)");
            }
            if (environment.IncludeDirectories.Count > 0)
            {
                cmake.AppendLine($"target_include_directories({name} PRIVATE");
                foreach (string include in environment.IncludeDirectories)
                {
                    cmake.AppendLine($"    {ProjectPath(include)}");
                }
                cmake.AppendLine(")");
            }
            if (environment.Definitions.Count > 0)
            {
                cmake.AppendLine($"target_compile_definitions({name} PRIVATE {string.Join(' ', environment.Definitions.Select(CMakeToolChain.Quote))})");
            }
        }
    }
}
