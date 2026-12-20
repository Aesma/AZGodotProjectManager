using System.Text.Json;

namespace AZGodotBuildTool;

internal sealed class CMakeCompilationDatabase
{
    private sealed record Entry(string Directory, string File, string? Output, string? Command, string[]? Arguments);

    private readonly BuildTarget target;
    private readonly ILookup<string, Entry> files;

    private CMakeCompilationDatabase(BuildTarget target, IEnumerable<Entry> entries)
    {
        this.target = target;
        files = entries.ToLookup(entry => Path.GetFullPath(entry.File, entry.Directory),
            BuildHostPlatform.Current.PathComparer);
    }

    public static CMakeCompilationDatabase? Load(string build, BuildTarget target)
    {
        string path = Path.Combine(build, "compile_commands.json");
        if (!File.Exists(path))
        {
            return null;
        }
        using var stream = File.OpenRead(path);
        var entries = JsonSerializer.Deserialize<Entry[]>(stream,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return new CMakeCompilationDatabase(target, entries ?? []);
    }

    public CompileUnit? Complete(CompileUnit unit)
    {
        if (unit.Target != target)
        {
            return null;
        }

        // CMake can compile the same file for several products and configurations.
        // Older versions omit "output"; their object path is still in the command.
        string marker = "CMakeFiles/" + unit.BackendTarget + ".dir/";
        if (unit.Environment.MultiConfig)
        {
            marker += target.Configuration + "/";
        }
        bool Matches(string path) => path.Replace('\\', '/').Contains(marker, StringComparison.Ordinal);

        IReadOnlyList<string>? selected = null;
        string directory = unit.WorkingDirectory;
        foreach (var entry in files[unit.SourceFile])
        {
            if (entry.Output != null && !Matches(entry.Output))
            {
                continue;
            }
            IReadOnlyList<string> args = entry.Arguments ?? BuildHostPlatform.Current.ParseArguments(entry.Command ?? "");
            if (args.Count < 2 || string.IsNullOrWhiteSpace(args[0]) ||
                (entry.Output == null && !args.Any(Matches)))
            {
                continue;
            }

            // Never choose one of two competing invocations by JSON order.
            if (selected != null)
            {
                return null;
            }
            selected = args;
            directory = entry.Directory;
        }

        return selected == null ? null :
            unit.Environment.CompleteArguments(unit with { WorkingDirectory = directory }, selected);
    }
}
