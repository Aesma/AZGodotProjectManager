using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace AZGodotHeaderTool;

// Clang's MSVC compatibility mode still defines __clang__. Let the actual target
// preprocessor choose header branches, then parse those branches with libclang.
internal static class TargetBranches
{
    private static readonly Regex Directive = new(
        @"(?m)^[ \t]*#[ \t]*(?<kind>if|ifdef|ifndef|elif)\b(?:\\\r?\n|[^\r\n])*");
    private static readonly Regex NonCode = new(
        """//[^\n]*|/\*[\s\S]*?\*/|R"(?<d>[^\s()\\]{0,16})\([\s\S]*?\)\k<d>"|"(?:\\[\s\S]|[^"\\])*"|'(?:\\[\s\S]|[^'\\])*'""");

    public static byte[]? Select(string compiler, bool msvc, string header, List<string> flags, List<string> nativeOptions)
    {
        byte[] original = File.ReadAllBytes(header);
        // Latin1 indices are UTF-8 byte offsets, including for non-ASCII comments and filenames.
        string source = Encoding.Latin1.GetString(original);
        if (!Directive.IsMatch(source))
        {
            return null;
        }
        string code = NonCode.Replace(source, m => Regex.Replace(m.Value, @"[^\r\n]", " "));
        var guard = Regex.Match(code, @"\A(?:\xEF\xBB\xBF)?\s*(?:#\s*pragma\s+once\s*)?#\s*ifndef\s+(\w+)\s*#\s*define\s+\1\b");
        var directives = Directive.Matches(code).Where(d => !guard.Success || d.Index >= guard.Length).ToArray();
        if (directives.Length == 0)
        {
            return null;
        }
        string temp = Directory.CreateTempSubdirectory("azreflect-").FullName;
        try
        {
            string token = "AZREFLECT_BRANCH_" + Guid.NewGuid().ToString("N") + "_";
            var probe = new StringBuilder(source.Length);
            int pos = 0;
            for (int i = 0; i < directives.Length; i++)
            {
                Match d = directives[i];
                int end = d.Index + d.Length;
                probe.Append(source, pos, end - pos).Append('\n').Append(token).Append(i);
                pos = end;
            }
            probe.Append(source, pos, source.Length - pos);
            string input = Path.Combine(temp, "branches.cpp");
            File.WriteAllBytes(input, Encoding.Latin1.GetBytes(probe.ToString()));
            var info = new ProcessStartInfo(compiler)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(header)!
            };
            foreach (string arg in msvc ? new[] { "/nologo", "/TP", "/EP", "/utf-8" } : ["-x", "c++", "-E", "-P"])
            {
                info.ArgumentList.Add(arg);
            }
            info.ArgumentList.Add((msvc ? "/I" : "-iquote") + Path.GetDirectoryName(header));
            AddFlags(info, flags, msvc);
            if (msvc)
            {
                foreach (string flag in nativeOptions.Where(f => f.StartsWith("/Zc:") || f.StartsWith("/EH") ||
                            f.StartsWith("/arch:") || f.StartsWith("/permissive") || f.StartsWith("/fp:")))
                {
                    info.ArgumentList.Add(flag);
                }
            }
            info.ArgumentList.Add(input);
            using var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {compiler}.");
            var errors = process.StandardError.ReadToEndAsync();
            var active = new HashSet<int>();
            while (process.StandardOutput.ReadLine() is { } line)
            {
                var trimmed = line.AsSpan().Trim();
                if (trimmed.StartsWith(token) && int.TryParse(trimmed[token.Length..], out int n))
                {
                    active.Add(n);
                }
            }
            process.WaitForExit();
            string diagnostic = errors.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"{header}: target preprocessing failed ({compiler}): {diagnostic}");
            }
            for (int i = 0; i < directives.Length; i++)
            {
                Match d = directives[i];
                string kind = d.Groups["kind"].Value == "elif" ? "#elif" : "#if";
                // Keep the directive on the original line, and every subsequent byte offset intact.
                var bytes = original.AsSpan(d.Index, d.Length);
                for (int j = 0; j < bytes.Length; j++)
                {
                    if (bytes[j] is not (10 or 13))
                    {
                        bytes[j] = (byte)' ';
                    }
                }
                byte[] replacement = Encoding.ASCII.GetBytes(kind + (active.Contains(i) ? " 1" : " 0"));
                int written = 0;
                for (int j = 0; written < replacement.Length; j++)
                {
                    if (bytes[j] is 10 or 13)
                    {
                        continue;
                    }
                    if (j + 1 < bytes.Length && bytes[j + 1] is 10 or 13)
                    {
                        bytes[j] = (byte)'\\';
                        continue;
                    }
                    bytes[j] = replacement[written++];
                }
            }
            return original;
        }
        finally
        {
            File.Delete(Path.Combine(temp, "branches.cpp"));
            Directory.Delete(temp);
        }
    }

    private static void AddFlags(ProcessStartInfo info, List<string> flags, bool msvc)
    {
        for (int i = 0; i < flags.Count; i++)
        {
            string flag = flags[i];
            if (!msvc)
            {
                info.ArgumentList.Add(flag);
                continue;
            }
            if (flag is "-isystem" or "-I" or "-include" or "-D" or "-U")
            {
                string prefix = flag switch
                {
                    "-include" => "/FI",
                    "-D" => "/D",
                    "-U" => "/U",
                    _ => "/I"
                };
                info.ArgumentList.Add(prefix + flags[++i]);
            }
            else if (flag.StartsWith("-I") || flag.StartsWith("-D") || flag.StartsWith("-U"))
            {
                info.ArgumentList.Add("/" + flag[1..]);
            }
            else if (flag.StartsWith("-std=c++"))
            {
                info.ArgumentList.Add("/std:" + flag[5..]);
            }
            else if (flag == "-fno-rtti")
            {
                info.ArgumentList.Add("/GR-");
            }
        }
    }
}
