namespace AZGodotBuildTool;

// The product registration unit has the target settings without any module's private options.
internal sealed record IdeProjectSettings(
    CompileUnit ProductUnit,
    IReadOnlyDictionary<NativeModule, IdeModuleSettings> Modules)
{
    public string TargetName => ProductUnit.Product.TargetName;
}
