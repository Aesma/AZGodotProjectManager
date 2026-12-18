using System.Diagnostics;

namespace AZGodotBuildTool;

internal static class CMakeExecutor
{
    public static void Run(string directory, params string[] args)
    {
        var info = new ProcessStartInfo("cmake")
        {
            WorkingDirectory = directory,
            UseShellExecute = false
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }
        info.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start CMake.");
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"cmake {args[0]} failed with exit code {process.ExitCode}.");
        }
    }
}
