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
    private static readonly Regex Arguments = new(
        @"\G\s*\(\s*(?<name>" + Identifier + @")\s*,\s*(?:::)?(?<parent>" + TypeName + @")\s*\)");
    private static readonly Regex ReflectionMarker = new(@"\bGD_(?:CLASS|STRUCT|PROPERTY|FUNCTION|GENERATED_BODY)\s*\(");

    public static void Generate(GodotProject project, List<NativeLibrary> libraries, NativeBuildPlan plan, BuildTarget target)
    {
        var all = new Dictionary<string, RegisteredClass>(StringComparer.Ordinal);
        foreach (var library in libraries)
        {
            foreach (var module in library.Modules)
            {
                var localClass = module.Sources.SelectMany(source => ReadClasses(module, source)).FirstOrDefault();
                if (localClass is not null)
                {
                    throw new InvalidOperationException(
                        $"{localClass.Location}: declare '{localClass.Name}' in a module header so it can be registered.");
                }
            }
            foreach (var module in library.Modules)
            {
                var owned = new List<RegisteredClass>();
                module.ReflectedHeaders.Clear();
                foreach (var header in module.Headers)
                {
                    string contents = File.ReadAllText(header);
                    if (ReflectionMarker.IsMatch(contents) && ReflectionMarker.IsMatch(Regex.Replace(
                            NonCode.Replace(contents, " "), @"(?m)^\s*#\s*define\b(?:\\\r?\n|[^\r\n])*", " ")))
                    {
                        module.ReflectedHeaders.Add(header);
                    }
                    foreach (var type in ReadClasses(module, header, contents))
                    {
                        owned.Add(type);
                        if (!all.TryAdd(type.Name, type))
                        {
                            throw new InvalidOperationException(
                                $"{type.Location}: duplicate Godot class '{type.Name}', first declared at {all[type.Name].Location}.");
                        }
                    }
                }
                WriteModuleRegistration(project, target, module, owned);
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
            WriteRegistration(project, target, product, ordered);
        }
    }

    private static IEnumerable<RegisteredClass> ReadClasses(NativeModule module, string path, string? contents = null)
    {
        var text = contents ?? File.ReadAllText(path);
        if (!text.Contains("GDCLASS", StringComparison.Ordinal))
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

    private static void WriteModuleRegistration(GodotProject project, BuildTarget target, NativeModule module, List<RegisteredClass> owned)
    {
        module.RegistrationSource = null;
        if (owned.Count == 0)
        {
            return;
        }
        // Compile each class registration with its declaring module's private definitions.
        string folder = Path.Combine(target.ConfigPath(Path.Combine(project.BuildDirectory, "generated")), ".modules", module.Name);
        module.RegistrationSource = Path.Combine(folder, "classes.cpp");
        var unit = new StringBuilder("#include <godot_cpp/core/class_db.hpp>\n");
        foreach (var header in owned.Select(c => c.Header).Distinct())
        {
            var include = Path.GetRelativePath(folder, header).Replace('\\', '/');
            unit.AppendLine($"#include \"{include}\"");
        }
        foreach (var type in owned)
        {
            unit.AppendLine($"void az_register_{type.Name}() {{ GDREGISTER_CLASS({type.QualifiedName}); }}");
        }
        NativeBuilder.WriteIfChanged(module.RegistrationSource, unit.ToString());
    }

    private static void WriteRegistration(GodotProject project, BuildTarget target, NativeProduct product, List<RegisteredClass> classes)
    {
        var output = new StringBuilder();
        output.AppendLine("#include <godot_cpp/godot.hpp>");
        output.AppendLine("#include <godot_cpp/core/class_db.hpp>");
        foreach (var type in classes)
        {
            output.AppendLine($"void az_register_{type.Name}();");
        }
        var entries = product.Modules.SelectMany(m => m.ReflectedHeaders).Select(h => ReflectionEntry(project, h)).ToArray();
        foreach (var entry in entries)
        {
            output.AppendLine($"void {entry}();");
        }
        output.AppendLine("""

            static void initialize(godot::ModuleInitializationLevel level) {
                if (level != godot::MODULE_INITIALIZATION_LEVEL_SCENE) return;
            """);
        foreach (var type in classes)
        {
            output.AppendLine($"    az_register_{type.Name}();");
        }
        foreach (var entry in entries)
        {
            output.AppendLine($"    {entry}();");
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
        NativeBuilder.WriteIfChanged(product.RegistrationFile(project, target), output.ToString());
    }

    internal static string ReflectionEntry(GodotProject project, string header)
    {
        string relative = Path.GetRelativePath(project.Root, header).Replace('\\', '/');
        var hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(relative));
        return "azreflect_" + Convert.ToHexString(hash.AsSpan(0, 12));
    }
}
