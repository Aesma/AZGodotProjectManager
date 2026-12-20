using System.Text;

namespace AZGodotBuildTool;

internal sealed class WindowsHostPlatform() : BuildHostPlatform(DesktopPlatform.Windows)
{
    internal override bool IsCurrent => OperatingSystem.IsWindows();
    public override ProjectFileFormat DefaultProjectFileFormat => ProjectFileFormat.VisualStudio;
    public override string ExecutableSuffix => ".exe";
    public override StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    // Windows command lines use pairs of backslashes before quotes for literal
    // backslashes. An unpaired one escapes the quote. Never execute the command.
    public override IReadOnlyList<string> ParseArguments(string command)
    {
        var args = new List<string>();
        var word = new StringBuilder();
        int i = 0;
        while (i < command.Length)
        {
            if (char.IsWhiteSpace(command[i]))
            {
                i++;
                continue;
            }
            bool quoted = false;
            while (i < command.Length && (quoted || !char.IsWhiteSpace(command[i])))
            {
                int start = i;
                while (i < command.Length && command[i] == '\\')
                {
                    i++;
                }
                int slashes = i - start;
                if (i < command.Length && command[i] == '"')
                {
                    i++;
                    word.Append('\\', slashes / 2);
                    if (slashes % 2 != 0)
                    {
                        word.Append('"');
                    }
                    else if (quoted && i < command.Length && command[i] == '"')
                    {
                        word.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = !quoted;
                    }
                }
                else
                {
                    word.Append('\\', slashes);
                    if (i < command.Length && (quoted || !char.IsWhiteSpace(command[i])))
                    {
                        word.Append(command[i++]);
                    }
                }
            }
            args.Add(word.ToString());
            word.Clear();
        }
        return args.AsReadOnly();
    }
}
