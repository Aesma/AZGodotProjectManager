using System.Text.Json;

namespace AZGodotBuildTool;

internal sealed record GodotApiRange(int Major, int MinMinor, int MaxMinor)
{
    public static GodotApiRange Supported { get; } = Load();
    public bool Contains(Version version) => version.Major == Major && version.Minor >= MinMinor && version.Minor <= MaxMinor;
    public override string ToString() => $"{Major}.{MinMinor}–{Major}.{MaxMinor}";

    private static GodotApiRange Load()
    {
        using var stream = typeof(GodotApiRange).Assembly.GetManifestResourceStream("godot_api_range.json")!;
        return JsonSerializer.Deserialize<GodotApiRange>(stream)!;
    }
}
