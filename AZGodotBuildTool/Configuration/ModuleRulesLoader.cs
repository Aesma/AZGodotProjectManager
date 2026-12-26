using System.Diagnostics;
using System.Reflection;
using System.Xml.Linq;

namespace AZGodotBuildTool;

internal sealed class ModuleRulesLoader(GodotProject project, IReadOnlyList<NativeLibrary> libraries)
{
    // Determine whether a native toolchain is needed before probing the compiler.
    // Reuse those unconfigured instances for the first plan only.
    private Dictionary<NativeModule, ModuleRules>? pending;

    public bool HasActiveModules(TargetType type) =>
        (pending ??= ReadRules()).Values.Any(rule => type == TargetType.Editor || rule.Type == ModuleType.Runtime);

    public IReadOnlyDictionary<NativeModule, ModuleRules> Load(BuildTarget target)
    {
        var result = pending ?? ReadRules();
        pending = null;
        foreach (var (module, rules) in result)
        {
            var typeBeforeConfiguration = rules.Type;
            if (typeBeforeConfiguration is not (ModuleType.Runtime or ModuleType.Editor))
            {
                throw new InvalidOperationException($"{module.RulesFile}: invalid module type.");
            }
            rules.Target = target;
            if (typeBeforeConfiguration == ModuleType.Runtime || target.Type == TargetType.Editor)
            {
                rules.Configure();
            }
            if (rules.Type != typeBeforeConfiguration)
            {
                throw new InvalidOperationException($"{module.RulesFile}: module type must not depend on the build target.");
            }
            if (rules.Type == ModuleType.Runtime && rules.EditorPlugins.Count != 0)
            {
                throw new InvalidOperationException($"{module.RulesFile}: only Editor modules may declare EditorPlugins.");
            }
        }
        return result;
    }

    private Dictionary<NativeModule, ModuleRules> ReadRules()
    {
        var rules = new Dictionary<NativeModule, ModuleRules>();
        foreach (var library in libraries)
        {
            ReadRules(project, library, NativeBuildPlan.StandaloneName(library, libraries), rules);
        }
        return rules;
    }

    private static void ReadRules(GodotProject project, NativeLibrary library,
        string targetName, Dictionary<NativeModule, ModuleRules> rulesByModule)
    {
        var ruleModules = library.Modules.Where(m => File.Exists(m.RulesFile)).ToArray();
        var ruleTypes = ruleModules.Length > 0 ? Compile(project, targetName, ruleModules).GetTypes() : [];
        var explicitRules = ruleModules.ToHashSet();
        foreach (var module in library.Modules)
        {
            ModuleRules rules;
            if (explicitRules.Contains(module))
            {
                var type = ruleTypes.SingleOrDefault(t =>
                    t.Name == module.Name && typeof(ModuleRules).IsAssignableFrom(t));
                if (type is null)
                {
                    throw new InvalidOperationException($"{module.RulesFile}: expected class {module.Name} : ModuleRules.");
                }
                rules = (ModuleRules)Activator.CreateInstance(type)!;
            }
            else
            {
                rules = new ModuleRules();
            }
            rules.ProjectDirectory = project.Root;
            rules.ModuleDirectory = module.Root;
            rulesByModule.Add(module, rules);
        }
    }

    private static Assembly Compile(GodotProject project, string targetName, NativeModule[] modules)
    {
        var folder = BuildPaths.RulesDirectory(project, targetName);
        string name = targetName + ".Rules";
        string path = Path.Combine(folder, name + ".csproj");
        var definition = new XElement("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"),
            new XElement("PropertyGroup", new XElement("TargetFramework", "net10.0"),
                new XElement("EnableDefaultCompileItems", "false"), new XElement("ImplicitUsings", "enable"),
                new XElement("NuGetAudit", "false")),
            new XElement("ItemGroup", new XElement("Using", new XAttribute("Include", "AZGodotBuildTool")),
                new XElement("Reference", new XAttribute("Include", "AZGodotBuildTool"),
                    new XElement("HintPath", typeof(ModuleRules).Assembly.Location), new XElement("Private", "false")),
                modules.Select(m => new XElement("Compile", new XAttribute("Include", m.RulesFile)))));
        FileUtilities.WriteIfChanged(path, definition.ToString());
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = folder,
            UseShellExecute = false
        };
        foreach (string arg in new[] { "build", path, "--nologo", "--verbosity", "quiet", "--configuration", "Release" })
        {
            info.ArgumentList.Add(arg);
        }
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start the .NET SDK.");
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Failed to compile {targetName} module rules.");
        }
        // The on-disk assembly is shared by host. Keep rule statics and file handles local to this evaluation.
        string assembly = Path.Combine(folder, "bin", "Release", "net10.0", name + ".dll");
        return Assembly.Load(File.ReadAllBytes(assembly));
    }
}
