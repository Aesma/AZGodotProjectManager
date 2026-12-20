using System.Text.Json;

namespace AZGodotBuildTool;

internal static class CMakeCapabilities
{
    internal sealed record Generator(string Name, bool PlatformSupport, bool ToolsetSupport, string[]? SupportedPlatforms);
    private static readonly Lazy<Generator[]> Available = new(() =>
    {
        using var capabilities = JsonDocument.Parse(CMakeExecutor.Query("-E", "capabilities"));
        return capabilities.RootElement.GetProperty("generators").Deserialize<Generator[]>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
    });

    private static readonly Lazy<string?> DefaultName = new(() =>
    {
        // capabilities does not mark the default. Match the starred entry against the exact names it reported.
        var line = CMakeExecutor.Query("--help").Split('\n').FirstOrDefault(s => s.TrimStart().StartsWith('*'));
        return line?.TrimStart().TrimStart('*').Split('=', 2)[0].Trim();
    });

    public static Generator? Resolve(ToolChainRequest request)
    {
        string? name = request.Generator ?? Environment.GetEnvironmentVariable("CMAKE_GENERATOR");
        if (string.IsNullOrEmpty(name))
        {
            if (!request.ExplicitArchitecture && request.Compiler == null && request.Toolset == null)
            {
                return null;
            }
            name = DefaultName.Value ?? throw new InvalidOperationException(
                "Cannot identify CMake's default generator for these options. Specify --generator.");
        }
        var generator = Available.Value.SingleOrDefault(item => item.Name == name)
            ?? throw new InvalidOperationException($"CMake does not support generator '{name}'.");
        if (request.Toolset != null && !generator.ToolsetSupport)
        {
            throw new InvalidOperationException($"Generator '{name}' does not support --toolset.");
        }
        return generator;
    }
}
