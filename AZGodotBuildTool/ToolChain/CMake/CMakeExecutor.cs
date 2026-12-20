using System.Diagnostics;

namespace AZGodotBuildTool;

internal static class CMakeExecutor
{
    // The environment of an IDE callback may extend PATH without selecting
    // another CMake installation. Use the resolved tool for both caching and execution.
    private static readonly Lazy<string> ResolvedTool = new(FindExecutable);
    public static string Executable => ResolvedTool.Value;

    private static string FindExecutable()
    {
        return FindOnPath("cmake") ?? throw new InvalidOperationException("Cannot find CMake on PATH.");
    }

    public static string? FindOnPath(string name)
    {
        if (Path.IsPathFullyQualified(name))
        {
            return name;
        }
        string suffix = BuildHostPlatform.Current.ExecutableSuffix;
        if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            name += suffix;
        }
        var search = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in search.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var file = Path.Combine(directory.Trim('"'), name);
            if (File.Exists(file))
            {
                return Path.GetFullPath(file);
            }
        }
        return null;
    }

    public static void Run(string directory, params string[] args) => Execute(directory, false, args);

    public static string Query(params string[] args) => Execute(Environment.CurrentDirectory, true, args);

    private static string Execute(string directory, bool capture, string[] args)
    {
        var info = new ProcessStartInfo(Executable)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = capture,
            UseShellExecute = false
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }
        info.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start CMake.");
        string output = capture ? process.StandardOutput.ReadToEnd() : "";
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"cmake {args[0]} failed with exit code {process.ExitCode}.");
        }
        return output;
    }
}
