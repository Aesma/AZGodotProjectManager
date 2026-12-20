using System.Text;

namespace AZGodotBuildTool;

internal static class CMakeProjectGenerator
{
    public static string WriteProject(GodotProject project, NativeBuildPlan plan, GodotCppSDK sdk,
        CMakeToolChain toolChain, CMakeTargetMap targetMap)
    {
        var target = plan.Target;
        var source = BuildPaths.CMakeDirectory(project, target);
        var paths = BuildPlatform.Get(target.Platform).Paths;
        var cmake = new StringBuilder();
        string root = Path.GetRelativePath(source, project.Root).Replace('\\', '/');
        cmake.AppendLine("cmake_minimum_required(VERSION 3.21)");
        cmake.AppendLine($"get_filename_component(AZGODOTBUILDTOOL_ROOT \"${{CMAKE_CURRENT_LIST_DIR}}/{root}\" ABSOLUTE)");
        cmake.AppendLine($"set(AZGODOTBUILDTOOL_GODOT_CPP {CMakeToolChain.Quote(sdk.SourceDirectory.Replace('\\', '/'))} CACHE PATH \"godot-cpp source directory\")");
        cmake.AppendLine($"set(CMAKE_BUILD_TYPE {target.Configuration} CACHE STRING \"Build configuration\")");
        toolChain.WritePlatformSettings(cmake, plan.TargetRules);
        cmake.AppendLine("project(AzNative LANGUAGES CXX)");
        toolChain.WriteToolChainSettings(cmake, plan);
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
            var binary = BuildPaths.StagedBinary(project, product, target);
            var stage = ProjectPath(Path.GetDirectoryName(binary)!);
            var suffix = target.Configuration.ToUpperInvariant();
            cmake.AppendLine($"set_target_properties({id} PROPERTIES");
            cmake.AppendLine("    PREFIX \"\"");
            if (link.RuntimeSearchPaths.Count != 0)
            {
                cmake.AppendLine($"    BUILD_WITH_INSTALL_RPATH TRUE INSTALL_RPATH {CMakeToolChain.Quote(string.Join(';', link.RuntimeSearchPaths))}");
            }
            cmake.AppendLine($"    OUTPUT_NAME {CMakeToolChain.Quote(Path.GetFileNameWithoutExtension(binary))}");
            cmake.AppendLine($"    LIBRARY_OUTPUT_DIRECTORY_{suffix} {stage}");
            cmake.AppendLine($"    RUNTIME_OUTPUT_DIRECTORY_{suffix} {stage}");
            cmake.AppendLine($"    ARCHIVE_OUTPUT_DIRECTORY_{suffix} {stage}");
            cmake.AppendLine($"    PDB_OUTPUT_DIRECTORY_{suffix} {stage})");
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
                toolChain.WriteLatestStandard(cmake, name);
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
