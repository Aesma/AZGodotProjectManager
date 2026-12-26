using System.Text;
using System.Text.RegularExpressions;

namespace AZGodotBuildTool;

internal static class RegistrationGenerator
{
    private sealed record RegisteredClass(string Name, string QualifiedName, string Parent,
        string Header, int Line, NativeModule Module)
    {
        public string Location => $"{Header}({Line})";
    }

    // Blanking literals and comments preserves source offsets for diagnostics.
    private static readonly Regex NonCode = new(
        """//[^\n]*|/\*[\s\S]*?\*/|R"(?<delimiter>[^\s()\\]{0,16})\([\s\S]*?\)\k<delimiter>"|"(?:\\[\s\S]|[^"\\])*"|'(?:\\[\s\S]|[^'\\])*'""");
    private const string Identifier = @"[\p{L}_][\p{L}\p{Nd}_]*";
    private const string TypeName = Identifier + @"(?:\s*::\s*" + Identifier + ")*";
    private static readonly Regex Token = new(
        @"(?m)^[ \t]*\#(?<directive>(?:\\\r?\n|[^\r\n])*)|" +
        @"\bnamespace\s*(?<namespace>" + TypeName + @")?\s*\{|" +
        @"\bGDCLASS\b|[{}]");
    private static readonly Regex IncludePath = new("""\G[ \t]*\#[ \t]*include[ \t]*["<](?<path>[^">\r\n]+)[">]""");
    private static readonly Regex Arguments = new(
        @"\G\s*\(\s*(?<name>" + Identifier + @")\s*,\s*(?:::)?(?<parent>" + TypeName + @")\s*\)");

    public static void Generate(GodotProject project, NativeBuildPlan plan)
    {
        var target = plan.Target;
        var all = new Dictionary<string, RegisteredClass>(StringComparer.Ordinal);
        foreach (var (library, standalone) in plan.StandaloneProducts)
        {
            foreach (var module in library.Modules.Where(plan.IsActive))
            {
                var localClass = module.Sources.SelectMany(source => ReadClasses(plan, standalone, module, source)).FirstOrDefault();
                if (localClass is not null)
                {
                    throw new InvalidOperationException(
                        $"{localClass.Location}: declare '{localClass.Name}' in a module header so it can be registered.");
                }
            }
            foreach (var module in library.Modules.Where(plan.IsActive))
            {
                var owned = new List<RegisteredClass>();
                foreach (var header in module.Headers)
                {
                    foreach (var type in ReadClasses(plan, standalone, module, header))
                    {
                        owned.Add(type);
                        if (!all.TryAdd(type.Name, type))
                        {
                            throw new InvalidOperationException(
                                $"{type.Location}: duplicate Godot class '{type.Name}', first declared at {all[type.Name].Location}.");
                        }
                    }
                }
                var plugins = plan.GetRules(module).EditorPlugins.ToHashSet(StringComparer.Ordinal);
                foreach (var plugin in plugins)
                {
                    if (!owned.Any(type => type.Name == plugin))
                    {
                        throw new InvalidOperationException($"{module.RulesFile}: editor plugin '{plugin}' must be a GDCLASS in this module.");
                    }
                }
                plan.SetRegistrationSource(module, WriteModuleRegistration(project, target, module, owned, plugins));
            }
        }

        foreach (var product in plan.Products)
        {
            var modules = product.Modules.ToHashSet();
            var ordered = new List<RegisteredClass>();
            var visiting = new HashSet<string>();
            var done = new HashSet<string>();
            void Visit(RegisteredClass type)
            {
                if (done.Contains(type.Name))
                {
                    return;
                }
                if (!visiting.Add(type.Name))
                {
                    throw new InvalidOperationException($"{type.Location}: inheritance cycle at '{type.Name}'.");
                }
                if (all.TryGetValue(type.Parent, out var parent))
                {
                    if (plan.GetRules(type.Module).Type == ModuleType.Runtime && plan.GetRules(parent.Module).Type == ModuleType.Editor)
                    {
                        throw new InvalidOperationException($"{type.Location}: Runtime class '{type.Name}' cannot inherit Editor class '{type.Parent}'.");
                    }
                    if (!modules.Contains(parent.Module))
                    {
                        throw new InvalidOperationException(
                            $"{type.Location}: base '{type.Parent}' is outside '{product.TargetName}'; declare its module dependency.");
                    }
                    Visit(parent);
                }
                visiting.Remove(type.Name);
                done.Add(type.Name);
                ordered.Add(type);
            }

            foreach (var type in all.Values.Where(t => modules.Contains(t.Module)))
            {
                Visit(type);
            }
            WriteRegistration(project, plan, product, ordered);
        }
    }

    private static IEnumerable<RegisteredClass> ReadClasses(NativeBuildPlan plan, NativeProduct standalone,
        NativeModule module, string path)
    {
        plan.CheckRuntimeInput(module, path);
        var text = File.ReadAllText(path);
        bool checkIncludes = plan.GetRules(module).Type == ModuleType.Runtime && plan.EditorInputs.Count > 0;
        if (!text.Contains("GDCLASS", StringComparison.Ordinal) && !checkIncludes)
        {
            yield break;
        }
        var code = NonCode.Replace(text, m => Regex.Replace(m.Value, @"[^\n]", " "));
        var guard = Regex.Match(code, @"\A\s*(?:#\s*pragma\s+once\s*)?#\s*ifndef\s+(\w+)\s*#\s*define\s+\1\b");
        var namespaces = new Stack<string>();
        var conditions = new Stack<bool>();
        foreach (Match token in Token.Matches(code))
        {
            if (token.Groups["directive"].Success)
            {
                string directive = token.Groups["directive"].Value.Trim();
                if (checkIncludes && directive.StartsWith("include", StringComparison.Ordinal) &&
                    IncludePath.Match(text, token.Index) is { Success: true } include)
                {
                    // A relative include can bypass both module dependencies and PrivateIncludePaths.
                    string name = include.Groups["path"].Value;
                    var paths = plan.GetCompileEnvironment(standalone, module).IncludeDirectories;
                    foreach (string root in paths.Prepend(Path.GetDirectoryName(path)!))
                    {
                        if (!Path.IsPathFullyQualified(root))
                        {
                            continue; // Foreign SDK include path during a cross-platform export.
                        }
                        string file = Path.GetFullPath(name, root);
                        if (File.Exists(file))
                        {
                            plan.CheckRuntimeInput(module, file);
                            break;
                        }
                    }
                }
                if (Regex.IsMatch(directive, @"^if(?:def|ndef)?\b"))
                {
                    conditions.Push(guard.Success && token.Index < guard.Length);
                }
                else if (Regex.IsMatch(directive, @"^endif\b") && conditions.Count > 0)
                {
                    conditions.Pop();
                }
                else if (Regex.IsMatch(directive, @"^(?:else|elif)\b") && conditions.Count > 0)
                {
                    conditions.Pop();
                    conditions.Push(false);
                }
            }
            else if (token.Value.EndsWith('{'))
            {
                namespaces.Push(Regex.Replace(token.Groups["namespace"].Value, @"\s+", ""));
            }
            else if (token.Value == "}")
            {
                if (namespaces.Count > 0)
                {
                    namespaces.Pop();
                }
            }
            else
            {
                int line = 1 + code.AsSpan(0, token.Index).Count('\n');
                if (conditions.Contains(false))
                {
                    throw new InvalidOperationException(
                        $"{path}({line}): conditional GDCLASS declarations are not supported.");
                }
                var args = Arguments.Match(code, token.Index + token.Length);
                if (!args.Success)
                {
                    throw new InvalidOperationException($"{path}({line}): expected GDCLASS(ClassName, BaseClass).");
                }
                string name = args.Groups["name"].Value;
                string parent = Regex.Replace(args.Groups["parent"].Value, @"\s+", "").Split("::")[^1];
                string qualified = string.Join("::", namespaces.Reverse().Where(n => n.Length != 0).Append(name));
                yield return new(name, "::" + qualified, parent, path, line, module);
            }
        }
    }

    private static string? WriteModuleRegistration(GodotProject project, BuildTarget target, NativeModule module,
        List<RegisteredClass> owned, HashSet<string> plugins)
    {
        if (owned.Count == 0)
        {
            return null;
        }
        // Compile each class registration with its declaring module's private definitions.
        string folder = Path.Combine(BuildPaths.GeneratedDirectory(project, target), ".modules", module.Name);
        string source = Path.Combine(folder, "classes.cpp");
        var unit = new StringBuilder("#include <godot_cpp/core/class_db.hpp>\n");
        if (plugins.Count > 0)
        {
            unit.AppendLine("#include <godot_cpp/classes/editor_plugin.hpp>");
            unit.AppendLine("#include <godot_cpp/classes/editor_plugin_registration.hpp>");
            unit.AppendLine("#include <type_traits>");
        }
        foreach (var header in owned.Select(c => c.Header).Distinct())
        {
            var include = Path.GetRelativePath(folder, header).Replace('\\', '/');
            unit.AppendLine($"#include \"{include}\"");
        }
        foreach (var type in owned)
        {
            unit.AppendLine($"void az_register_{type.Name}() {{ GDREGISTER_CLASS({type.QualifiedName}); }}");
            if (plugins.Contains(type.Name))
            {
                unit.AppendLine($"static_assert(std::is_base_of_v<godot::EditorPlugin, {type.QualifiedName}>);");
                unit.AppendLine($"void az_enable_{type.Name}() {{ godot::EditorPlugins::add_by_type<{type.QualifiedName}>(); }}");
            }
        }
        FileUtilities.WriteIfChanged(source, unit.ToString());
        return source;
    }

    private static void WriteRegistration(GodotProject project, NativeBuildPlan plan, NativeProduct product, List<RegisteredClass> classes)
    {
        var target = plan.Target;
        var editor = classes.Where(type => plan.GetRules(type.Module).Type == ModuleType.Editor).ToList();
        var plugins = editor.Where(type => plan.GetRules(type.Module).EditorPlugins.Contains(type.Name)).ToList();
        var output = new StringBuilder();
        output.AppendLine("#include <godot_cpp/godot.hpp>");
        output.AppendLine("#include <godot_cpp/core/class_db.hpp>");
        if (editor.Count > 0)
        {
            output.AppendLine("#include <godot_cpp/classes/engine.hpp>");
        }
        foreach (var type in classes)
        {
            output.AppendLine($"void az_register_{type.Name}();");
        }
        foreach (var plugin in plugins)
        {
            output.AppendLine($"void az_enable_{plugin.Name}();");
        }
        output.AppendLine("""

            static void initialize(godot::ModuleInitializationLevel level) {
                if (level == godot::MODULE_INITIALIZATION_LEVEL_SCENE) {
            """);
        foreach (var type in classes.Where(type => plan.GetRules(type.Module).Type == ModuleType.Runtime))
        {
            output.AppendLine($"        az_register_{type.Name}();");
        }
        output.AppendLine("    }");
        if (editor.Count > 0)
        {
            output.AppendLine("    if (level == godot::MODULE_INITIALIZATION_LEVEL_EDITOR && godot::Engine::get_singleton()->is_editor_hint()) {");
            foreach (var type in editor)
            {
                output.AppendLine($"        az_register_{type.Name}();");
            }
            foreach (var plugin in plugins)
            {
                output.AppendLine($"        az_enable_{plugin.Name}();");
            }
            output.AppendLine("    }");
        }
        output.AppendLine($$"""
            }

            static void terminate(godot::ModuleInitializationLevel) {}

            extern "C" GDExtensionBool GDE_EXPORT {{product.Owner.Symbol}}(
                    GDExtensionInterfaceGetProcAddress get_proc_address, GDExtensionClassLibraryPtr library,
                    GDExtensionInitialization *initialization) {
                godot::GDExtensionBinding::InitObject init(get_proc_address, library, initialization);
                init.register_initializer(initialize);
                init.register_terminator(terminate);
                init.set_minimum_library_initialization_level(godot::MODULE_INITIALIZATION_LEVEL_SCENE);
                return init.init();
            }
            """);
        FileUtilities.WriteIfChanged(product.RegistrationFile(project, target), output.ToString());
    }
}
