namespace AZGodotBuildTool;

// A snapshot for one target configuration. Libraries and modules retain their discovery identities.
internal sealed record IdeBuildSettings(
    BuildTarget Target,
    string Compiler,
    CppStandardVersion CppStandard,
    string StandardOption,
    IReadOnlyDictionary<NativeLibrary, IdeProjectSettings> Projects,
    IReadOnlyDictionary<NativeModule, IdeModuleSettings> Modules);

internal sealed record IdeProjectSettings(
    string TargetName,
    string PlatformToolset,
    string SdkVersion,
    string IncludeDirectories,
    string Definitions);

internal sealed record IdeModuleSettings(
    IReadOnlyList<string> IncludeDirectories,
    IReadOnlyList<string> Definitions,
    CppStandardVersion CppStandard,
    string StandardOption);
