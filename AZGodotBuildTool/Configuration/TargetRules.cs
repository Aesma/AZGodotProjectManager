namespace AZGodotBuildTool;

internal abstract class TargetRules(BuildTarget target)
{
    public BuildTarget Target { get; } = target;
    public ToolChainRequest Request => Target.Request;
    public CppStandardVersion CppStandard { get; set; } = CppStandardVersion.Default;
    public string GodotCppTarget => Target.Configuration == "Debug" ? "template_debug" : "template_release";
}
