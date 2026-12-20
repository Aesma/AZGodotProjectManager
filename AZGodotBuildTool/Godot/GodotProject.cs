namespace AZGodotBuildTool;

internal sealed record GodotProject(string Root, string? BuildToolPath, string GodotCppSourceDir, string ApiVersion)
{
    public string BuildDirectory => Path.Combine(Root, ".build");
}
