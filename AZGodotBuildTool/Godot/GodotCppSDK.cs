using System.Text.Json;

namespace AZGodotBuildTool;

internal sealed record GodotCppSDK(string SourceDirectory, string ApiFile)
{
    // Projects with only prebuilt addons have no configured SDK to query.
    internal sealed record BuildSettings(string Precision = "single", bool Threads = true);

    public static GodotCppSDK Resolve(GodotProject project, bool validate)
    {
        string root = project.GodotCppSourceDir;
        string file = $"extension_api-{project.ApiVersion.Replace('.', '-')}.json";
        string apiFile = Path.Combine(root, "gdextension", file);
        if (validate)
        {
            if (!File.Exists(Path.Combine(root, "CMakeLists.txt")))
            {
                throw new InvalidOperationException($"godot-cpp not found at '{root}'. See AZGodotBuildTool --help.");
            }
            if (!File.Exists(apiFile))
            {
                throw new InvalidOperationException($"Expected godot-cpp with gdextension/{file} at '{root}'.");
            }
            CheckApiVersion(apiFile, project.ApiVersion);
        }
        return new(root, apiFile);
    }

    private static void CheckApiVersion(string path, string expected)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("header", out var header) || header.ValueKind != JsonValueKind.Object ||
                !header.TryGetProperty("version_major", out var major) || major.ValueKind != JsonValueKind.Number ||
                !header.TryGetProperty("version_minor", out var minor) || minor.ValueKind != JsonValueKind.Number ||
                !major.TryGetInt32(out int majorVersion) || !minor.TryGetInt32(out int minorVersion))
            {
                throw new InvalidOperationException($"Missing or invalid Godot API version header in '{path}'.");
            }
            string actual = $"{majorVersion}.{minorVersion}";
            if (actual != expected)
            {
                throw new InvalidOperationException($"Expected Godot API {expected}, found {actual} in '{path}'.");
            }
        }
        catch (JsonException error)
        {
            throw new InvalidOperationException($"Invalid Godot API JSON in '{path}': {error.Message}", error);
        }
    }
}
