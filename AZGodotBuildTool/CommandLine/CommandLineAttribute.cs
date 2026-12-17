namespace AZGodotBuildTool;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class CommandLineAttribute(string name, string? fixedValue = null) : Attribute
{
    public string? FixedValue { get; } = fixedValue;
    public bool InlineValue => name.EndsWith('=');
    public bool GlobalOnly { get; init; }

    public bool Matches(string argument)
    {
        if (InlineValue)
        {
            return argument.StartsWith(name, StringComparison.OrdinalIgnoreCase);
        }
        var comparison = GlobalOnly || name.StartsWith("--", StringComparison.Ordinal)
            ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return argument.Equals(name, comparison);
    }
}
