namespace AZGodotBuildTool;

internal static class FileUtilities
{
    public static void WriteIfChanged(string path, string contents)
    {
        contents = contents.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
        if (File.Exists(path) && File.ReadAllText(path) == contents)
        {
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, contents);
            File.Move(temporary, path, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
