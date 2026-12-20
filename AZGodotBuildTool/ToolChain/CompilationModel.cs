namespace AZGodotBuildTool;

internal sealed record CompilationModel(BuildTarget Target, ToolChainEnvironment Environment,
    IReadOnlyList<CompileUnit> Units)
{
    public IEnumerable<CompileUnit> ForProduct(NativeProduct product) =>
        Units.Where(unit => unit.Product == product);

    public IEnumerable<CompileUnit> ForModule(NativeProduct product, NativeModule module) =>
        ForProduct(product).Where(unit => unit.Module == module);

    public CompileUnit ForSource(NativeProduct product, NativeModule? module, string path) =>
        ForProduct(product).Single(unit => unit.Module == module &&
            BuildHostPlatform.Current.PathComparer.Equals(unit.SourceFile, path));
}
