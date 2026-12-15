namespace AZGodotBuildTool;

internal sealed class TargetRules(BuildTarget target)
{
    public BuildTarget Target { get; } = target;
    public string GodotCppTarget => Target.Configuration == "Debug" ? "template_debug" : "template_release";
}
