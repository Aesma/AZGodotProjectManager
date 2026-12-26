using System.Diagnostics;

namespace AZGodotBuildTool;

internal static class GameExporter
{
    public static void Export(GodotProject project, NativeBuilder builder, BuildTarget target, string preset)
    {
        if (target.Type != TargetType.Game)
        {
            throw new InvalidOperationException("Only Game targets can be exported.");
        }
        string? configured = Environment.GetEnvironmentVariable("GODOT");
        string executable = string.IsNullOrWhiteSpace(configured) ? "godot" : configured;
        var validation = new ExportValidator(project, target, preset);

        builder.BuildCore(project, rebuild: false, (plan, prepared) =>
        {
            validation.CheckDeployment(plan, prepared);
            Directory.CreateDirectory(Path.GetDirectoryName(validation.Output)!);
            RunGodot(executable, project, target, "--import");
            RunGodot(executable, project, target, target.Configuration == "Debug" ? "--export-debug" : "--export-release",
                preset, validation.Output);
            validation.CheckPackage(plan);
        });
        Console.WriteLine($"Verified {target.Configuration} game export: {validation.Output}");
    }

    private static void RunGodot(string executable, GodotProject project, BuildTarget target, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = project.Root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            ArgumentList = { "--headless", "--path", project.Root }
        };
        // A clean Release deployment has no debug mapping. Let the editor doing
        // the import load the Game library without adding an editor key to the PCK.
        start.Environment["GODOT_EDITOR_CUSTOM_FEATURES"] = target.Configuration.ToLowerInvariant();
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start Godot. Set GODOT to the editor executable.");
        bool error = false;
        while (process.StandardError.ReadLine() is string line)
        {
            Console.Error.WriteLine(line);
            error |= line.Contains("ERROR:", StringComparison.Ordinal);
        }
        process.WaitForExit();
        if (process.ExitCode != 0 || error)
        {
            throw new InvalidOperationException($"Godot {arguments[0]} reported errors (exit code {process.ExitCode}).");
        }
    }
}
