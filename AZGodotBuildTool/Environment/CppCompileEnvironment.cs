namespace AZGodotBuildTool;

public enum CppStandardVersion
{
    Cpp17,
    Cpp20,
    Cpp23,
    Latest,
    Default = Cpp23,
    Minimum = Cpp17
}

internal sealed class CppCompileEnvironment
{
    public CppStandardVersion CppStandard { get; set; } = CppStandardVersion.Default;
    public bool UseStaticCrt { get; set; }
    public List<string> IncludeDirectories { get; } = [];
    public List<string> Definitions { get; } = [];

    public CppCompileEnvironment() { }

    public CppCompileEnvironment(CppCompileEnvironment other)
    {
        CppStandard = other.CppStandard;
        UseStaticCrt = other.UseStaticCrt;
        IncludeDirectories.AddRange(other.IncludeDirectories);
        Definitions.AddRange(other.Definitions);
    }

    public static CppStandardVersion ValidateStandard(CppStandardVersion standard, string owner)
    {
        if (!Enum.IsDefined(standard))
        {
            throw new InvalidOperationException($"{owner}: invalid C++ standard value {(int)standard}.");
        }
        return standard;
    }

    // Aliases such as Default must have the same stable key as their underlying standard.
    public static string StandardKey(CppStandardVersion standard) => standard switch
    {
        CppStandardVersion.Cpp17 => nameof(CppStandardVersion.Cpp17),
        CppStandardVersion.Cpp20 => nameof(CppStandardVersion.Cpp20),
        CppStandardVersion.Cpp23 => nameof(CppStandardVersion.Cpp23),
        CppStandardVersion.Latest => nameof(CppStandardVersion.Latest),
        _ => throw new InvalidOperationException($"Invalid C++ standard value {(int)standard}.")
    };
}
